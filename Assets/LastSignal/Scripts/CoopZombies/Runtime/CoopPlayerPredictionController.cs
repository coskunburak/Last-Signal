using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Client-Side Prediction (CSP), redundant 3-frame input sender, and smooth 0.08s visual
    /// camera root reconciliation controller (S022 WP-01..WP-05).
    /// </summary>
    public sealed class CoopPlayerPredictionController : MonoBehaviour
    {
        [Header("Prediction & Visual Smoothing (S022)")]
        [SerializeField] private Transform _visualCameraRoot;
        [SerializeField, Range(0.01f, 0.25f)] private float _visualSmoothingDurationSeconds = CoopPredictionConstants.VisualSmoothingDurationSeconds;
        [SerializeField] private bool _useCharacterControllerMove = true;

        private readonly byte[] _inputPacketTxBuffer = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
        private readonly CoopBandwidthWindowMeter _inputBandwidthMeter = new CoopBandwidthWindowMeter();

        private CoopClientPredictionEngine _engine;
        private CoopPlayerController _playerController;
        private CharacterController _characterController;
        private ICoopNetworkTransport _transport;
        private CoopSnapshotReceiver _snapshotReceiver;
        private byte _localPlayerSlot = 1;
        private Vector3 _visualRootBaseLocalPosition;
        private bool _hasVisualRootBaseLocalPosition;
        private bool _snapshotSubscribed;
        private bool _forcePredictionModeForTest;
        private bool _allowHostLoopbackSendForTest;
        private float _floorHeightY;
        private bool _enforceFloorClamp = true;

        private ClientPredictionReplayStepper _cachedCollisionReplayDelegate;
        private float _replayActiveFloorY;

        public CoopClientPredictionEngine Engine
        {
            get
            {
                EnsureEngineInitialized();
                return _engine;
            }
        }

        public Transform VisualCameraRoot => _visualCameraRoot;
        public float VisualSmoothingDurationSeconds => _visualSmoothingDurationSeconds;
        public byte LocalPlayerSlot => _localPlayerSlot;
        public CoopPredictedState CurrentPredictedState => Engine.CurrentState;
        public CoopReconciliationResult LastReconciliationResult { get; private set; }
        public CoopBandwidthWindowMeter InputBandwidthMeter => _inputBandwidthMeter;
        public long TotalInputPacketsSent { get; private set; }
        public long TotalInputBytesSent { get; private set; }

        public bool IsRemoteClientPredictionActive
        {
            get
            {
                if (_forcePredictionModeForTest)
                    return true;
                return _transport != null && _transport.IsConnected && !_transport.IsHost;
            }
        }

        public event Action<CoopReconciliationResult> ReconciliationApplied;

        private void Awake()
        {
            EnsureEngineInitialized();
            CacheLocalComponents();
        }

        public void Configure(
            CoopPlayerController playerController,
            CharacterController characterController,
            Transform visualCameraRoot,
            ICoopNetworkTransport transport = null,
            byte localPlayerSlot = 1)
        {
            EnsureEngineInitialized();
            _playerController = playerController != null ? playerController : GetComponent<CoopPlayerController>();
            _characterController = characterController != null ? characterController : GetComponent<CharacterController>();
            SetVisualCameraRoot(visualCameraRoot);

            if (_playerController != null)
                _engine.Tuning = _playerController.BuildMovementTuning();

            ResetToCurrentTransform();

            if (transport != null)
                BindTransport(transport, localPlayerSlot);
        }

        public void SetVisualCameraRoot(Transform visualCameraRoot)
        {
            if (visualCameraRoot == null)
                return;

            bool changed = !ReferenceEquals(_visualCameraRoot, visualCameraRoot);
            _visualCameraRoot = visualCameraRoot;
            if (changed || !_hasVisualRootBaseLocalPosition)
            {
                _visualRootBaseLocalPosition = _visualCameraRoot.localPosition;
                _hasVisualRootBaseLocalPosition = true;
            }
        }

        public void SetVisualSmoothingDuration(float seconds)
        {
            _visualSmoothingDurationSeconds = Mathf.Clamp(seconds, 0.01f, 0.25f);
            Engine.VisualSmoothing.Configure(_visualSmoothingDurationSeconds);
        }

        public void SetSimulationEnvironmentOptions(
            bool useCharacterControllerMove,
            float floorHeightY = 0f,
            bool enforceFloorClamp = true)
        {
            _useCharacterControllerMove = useCharacterControllerMove;
            _floorHeightY = floorHeightY;
            _enforceFloorClamp = enforceFloorClamp;
        }

        public void SetPredictionTestOverrides(bool forcePredictionMode, bool allowHostLoopbackSend = false)
        {
            _forcePredictionModeForTest = forcePredictionMode;
            _allowHostLoopbackSendForTest = allowHostLoopbackSend;
        }

        public void BindTransport(ICoopNetworkTransport transport, byte localPlayerSlot = 1)
        {
            _transport = transport;
            _localPlayerSlot = (byte)Mathf.Clamp(localPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            ResetToCurrentTransform();
        }

        public void UnbindTransport()
        {
            _transport = null;
        }

        public void BindSnapshotReceiver(CoopSnapshotReceiver receiver)
        {
            if (ReferenceEquals(_snapshotReceiver, receiver))
            {
                if (_snapshotReceiver != null && !_snapshotSubscribed)
                {
                    _snapshotReceiver.SnapshotAccepted += HandleSnapshotAccepted;
                    _snapshotSubscribed = true;
                }
                return;
            }

            UnbindSnapshotReceiver();
            _snapshotReceiver = receiver;
            if (_snapshotReceiver != null)
            {
                _snapshotReceiver.SnapshotAccepted += HandleSnapshotAccepted;
                _snapshotSubscribed = true;
            }
        }

        public void UnbindSnapshotReceiver()
        {
            UnsubscribeSnapshotReceiver();
            _snapshotReceiver = null;
        }

        private void UnsubscribeSnapshotReceiver()
        {
            if (_snapshotSubscribed && _snapshotReceiver != null)
                _snapshotReceiver.SnapshotAccepted -= HandleSnapshotAccepted;
            _snapshotSubscribed = false;
        }

        public void ResetToCurrentTransform()
        {
            EnsureEngineInitialized();
            Vector3 pos = transform.position;
            float yaw = transform.eulerAngles.y;
            float pitch = _playerController != null ? _playerController.LookPitchDeg : 0f;
            bool grounded = _characterController == null || _characterController.isGrounded;
            _engine.Reset(new Vec3(pos.x, pos.y, pos.z), yaw, pitch, grounded);
            _inputBandwidthMeter.Reset();
            TotalInputPacketsSent = 0L;
            TotalInputBytesSent = 0L;
            LastReconciliationResult = default;
            ApplyVisualOffsetToCameraRoot();
        }

        public void RecordAndPredict(in CoopMovementInputFrame frame)
        {
            EnsureEngineInitialized();
            using (CoopProfilerMarkers.PredictionStep.Auto())
            {
                if (_playerController != null)
                    _engine.Tuning = _playerController.BuildMovementTuning();

                CoopMovementInputFrame quantized = CoopMovementInputPacketCodec.QuantizeFrame(in frame);
                Vector3 knockbackUnity = _playerController != null ? _playerController.ExternalKnockbackVelocity : Vector3.zero;
                var knockback = new Vec3(knockbackUnity.x, knockbackUnity.y, knockbackUnity.z);

                if (CanStepWithCharacterController())
                {
                    CoopPredictedState prev = _engine.CurrentState;
                    CoopPredictedState simulated = CoopPlayerKinematicSimulator.Step(
                        in prev,
                        in quantized,
                        _engine.Tuning,
                        in knockback,
                        floorHeightY: _floorHeightY,
                        enforceFloorClamp: false);

                    Vector3 delta = new Vector3(
                        simulated.Position.X - prev.Position.X,
                        simulated.Position.Y - prev.Position.Y,
                        simulated.Position.Z - prev.Position.Z);

                    transform.rotation = Quaternion.Euler(0f, simulated.YawDeg, 0f);
                    _characterController.Move(delta);

                    Vector3 actualPos = transform.position;
                    float dt = quantized.DeltaTime > 0f ? quantized.DeltaTime : CoopPredictionConstants.DefaultFixedDeltaTime;
                    var observedVel = new Vec3(
                        (actualPos.x - prev.Position.X) / dt,
                        simulated.Velocity.Y,
                        (actualPos.z - prev.Position.Z) / dt);

                    var observed = new CoopPredictedState(
                        quantized.Tick,
                        new Vec3(actualPos.x, actualPos.y, actualPos.z),
                        observedVel,
                        simulated.YawDeg,
                        simulated.PitchDeg,
                        _characterController.isGrounded,
                        simulated.IsSprinting,
                        simulated.Stamina,
                        simulated.StaminaExhausted,
                        simulated.StaminaRegenDelay);

                    _engine.ForceCurrentStateAndRecord(in quantized, in observed);
                }
                else
                {
                    CoopPredictedState predicted = _engine.RecordAndPredict(
                        in quantized,
                        in knockback,
                        _floorHeightY,
                        _enforceFloorClamp);
                    ApplyPhysicsRootTransform(predicted.Position, predicted.YawDeg);
                }
            }
        }

        public int SendRedundantInputsIfReady()
        {
            if (_transport == null || !_transport.IsConnected)
                return 0;

            if (_transport.IsHost && !_allowHostLoopbackSendForTest)
                return 0;

            EnsureEngineInitialized();
            if (!_engine.TryBuildRedundantInputPacket(_localPlayerSlot, _inputPacketTxBuffer, out int bytesWritten))
                return 0;

            _transport.SendUnreliableInput(new ReadOnlySpan<byte>(_inputPacketTxBuffer, 0, bytesWritten));
            _inputBandwidthMeter.AdvanceTime(CoopSnapshotCodec.FixedTickStepSecondsDouble);
            _inputBandwidthMeter.RecordPacket(bytesWritten);
            TotalInputPacketsSent++;
            TotalInputBytesSent += bytesWritten;
            return bytesWritten;
        }

        public void ReconcileWithHost(uint ackTick, Vector3 authPos)
        {
            ReconcileWithHost(ackTick, authPos, Vector3.zero, true, hasAuthVelAndGrounded: false);
        }

        public CoopReconciliationResult ReconcileWithHost(
            uint ackTick,
            Vector3 authPos,
            Vector3 authVel,
            bool authGrounded,
            bool hasAuthVelAndGrounded)
        {
            EnsureEngineInitialized();
            using (CoopProfilerMarkers.PredictionReconcile.Auto())
            {
                if (_playerController != null)
                    _engine.Tuning = _playerController.BuildMovementTuning();

                bool useCcReplay = CanStepWithCharacterController();
                _replayActiveFloorY = _floorHeightY;

                CoopReconciliationResult result = _engine.ReconcileWithHost(
                    ackTick,
                    new Vec3(authPos.x, authPos.y, authPos.z),
                    new Vec3(authVel.x, authVel.y, authVel.z),
                    authGrounded,
                    hasAuthVelAndGrounded,
                    useCcReplay ? _cachedCollisionReplayDelegate : null,
                    _floorHeightY,
                    _enforceFloorClamp);

                LastReconciliationResult = result;

                if (result.Action == CoopReconciliationAction.ReplayAndSmooth ||
                    result.Action == CoopReconciliationAction.HardSnap)
                {
                    ApplyPhysicsRootTransform(result.PostReconcilePosition, _engine.CurrentState.YawDeg);
                    ApplyVisualOffsetToCameraRoot();
                }

                if (result.Action != CoopReconciliationAction.None)
                    ReconciliationApplied?.Invoke(result);

                return result;
            }
        }

        public void UpdateVisualSmoothing(float deltaSeconds)
        {
            EnsureEngineInitialized();
            _engine.VisualSmoothing.Step(deltaSeconds);
            ApplyVisualOffsetToCameraRoot();
        }

        private void LateUpdate()
        {
            if (_engine != null && _engine.VisualSmoothing.IsSmoothingActive)
                UpdateVisualSmoothing(Time.deltaTime);
        }

        private void HandleSnapshotAccepted(
            uint serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> _)
        {
            if (!IsRemoteClientPredictionActive || players == null)
                return;

            for (int i = 0; i < players.Count; i++)
            {
                PlayerSnapshotState p = players[i];
                if (p.Slot != _localPlayerSlot)
                    continue;

                var authPos = new Vector3(p.PosX, p.PosY, p.PosZ);
                if (p.HasAckInputTick)
                {
                    if (Engine.History.TryResolveAckTickFromLowByte(p.AckInputTickLow, out uint resolvedAckTick))
                        ReconcileWithHost(resolvedAckTick, authPos);
                }
                else if (!Engine.HasReconciled && Engine.History.Count == 0)
                {
                    Engine.SyncAuthoritativeSpawnOrTeleport(new Vec3(authPos.x, authPos.y, authPos.z));
                    ApplyPhysicsRootTransform(Engine.CurrentState.Position, Engine.CurrentState.YawDeg);
                    ApplyVisualOffsetToCameraRoot();
                }
                break;
            }
        }

        private CoopPredictedState ReplayWithCharacterController(
            in CoopPredictedState previous,
            in CoopMovementInputFrame input,
            in CoopMovementTuning tuning)
        {
            CoopPredictedState simulated = CoopPlayerKinematicSimulator.Step(
                in previous,
                in input,
                in tuning,
                default,
                _replayActiveFloorY,
                enforceFloorClamp: false);

            if (!CanStepWithCharacterController())
                return simulated;

            ApplyPhysicsRootTransform(previous.Position, simulated.YawDeg);
            Vector3 delta = new Vector3(
                simulated.Position.X - previous.Position.X,
                simulated.Position.Y - previous.Position.Y,
                simulated.Position.Z - previous.Position.Z);
            _characterController.Move(delta);

            Vector3 actualPos = transform.position;
            float dt = input.DeltaTime > 0f ? input.DeltaTime : CoopPredictionConstants.DefaultFixedDeltaTime;
            return new CoopPredictedState(
                input.Tick,
                new Vec3(actualPos.x, actualPos.y, actualPos.z),
                new Vec3(
                    (actualPos.x - previous.Position.X) / dt,
                    simulated.Velocity.Y,
                    (actualPos.z - previous.Position.Z) / dt),
                simulated.YawDeg,
                simulated.PitchDeg,
                _characterController.isGrounded,
                simulated.IsSprinting,
                simulated.Stamina,
                simulated.StaminaExhausted,
                simulated.StaminaRegenDelay);
        }

        private void ApplyPhysicsRootTransform(in Vec3 position, float yawDeg)
        {
            Vector3 targetPos = new Vector3(position.X, position.Y, position.Z);
            bool ccWasEnabled = _characterController != null && _characterController.enabled;
            if (ccWasEnabled)
                _characterController.enabled = false;

            transform.position = targetPos;
            transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);

            if (ccWasEnabled)
                _characterController.enabled = true;
        }

        private void ApplyVisualOffsetToCameraRoot()
        {
            if (_visualCameraRoot == null)
                return;

            if (!_hasVisualRootBaseLocalPosition)
            {
                _visualRootBaseLocalPosition = _visualCameraRoot.localPosition;
                _hasVisualRootBaseLocalPosition = true;
            }

            Vec3 worldOffset = _engine != null ? _engine.VisualSmoothing.CurrentWorldOffset : default;
            Vector3 unityWorldOffset = new Vector3(worldOffset.X, worldOffset.Y, worldOffset.Z);
            Vector3 localOffset = transform.InverseTransformVector(unityWorldOffset);
            _visualCameraRoot.localPosition = _visualRootBaseLocalPosition + localOffset;
        }

        private bool CanStepWithCharacterController()
        {
            return _useCharacterControllerMove
                && _characterController != null
                && _characterController.enabled
                && gameObject.activeInHierarchy;
        }

        private void CacheLocalComponents()
        {
            if (_playerController == null)
                _playerController = GetComponent<CoopPlayerController>();
            if (_characterController == null)
                _characterController = GetComponent<CharacterController>();

            if (_visualCameraRoot == null && _playerController != null)
            {
                if (_playerController.VisualCameraRoot != null)
                    _visualCameraRoot = _playerController.VisualCameraRoot;
                else if (_playerController.ViewCamera != null)
                    _visualCameraRoot = _playerController.ViewCamera.transform;
            }

            if (_visualCameraRoot != null && !_hasVisualRootBaseLocalPosition)
            {
                _visualRootBaseLocalPosition = _visualCameraRoot.localPosition;
                _hasVisualRootBaseLocalPosition = true;
            }
        }

        private void EnsureEngineInitialized()
        {
            if (_engine == null)
            {
                _engine = new CoopClientPredictionEngine();
                _engine.VisualSmoothing.Configure(_visualSmoothingDurationSeconds);
                _cachedCollisionReplayDelegate = ReplayWithCharacterController;
            }
        }

        private void OnEnable()
        {
            if (_snapshotReceiver != null && !_snapshotSubscribed)
            {
                _snapshotReceiver.SnapshotAccepted += HandleSnapshotAccepted;
                _snapshotSubscribed = true;
            }
        }

        private void OnDisable()
        {
            UnsubscribeSnapshotReceiver();
            _engine?.VisualSmoothing.Reset();
            ApplyVisualOffsetToCameraRoot();
        }

        private void OnDestroy()
        {
            UnbindSnapshotReceiver();
            UnbindTransport();
            ReconciliationApplied = null;
            _engine?.History.Clear();
        }
    }
}
