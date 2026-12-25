using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Canonical S022 Client-Side Prediction (CSP), redundant input, and reconciliation thresholds.
    /// Pure C# 9.0, zero UnityEngine references, zero heap allocations in tick paths.
    /// </summary>
    public static class CoopPredictionConstants
    {
        public const int RingBufferCapacity = 64;
        public const int RingBufferMask = RingBufferCapacity - 1;
        public const int RedundantInputFrames = 3;
        public const float IgnoreThresholdMeters = 0.08f;
        public const float HardSnapThresholdMeters = 2.50f;
        public const float VisualSmoothingDurationSeconds = 0.08f;
        public const float VisualSmoothingSnapEpsilonMeters = 0.0005f;
        public const int MaxReconcileReplayTicks = 64;
        public const float DefaultFixedDeltaTime = CoopSnapshotCodec.FixedTickStepSeconds;
    }

    [Flags]
    public enum CoopMovementInputFlags : byte
    {
        None = 0,
        Sprint = 1 << 0,
        Jump = 1 << 1,
        Aiming = 1 << 2,
        Downed = 1 << 3,
        HasOverdrive = 1 << 4,
        HasPowerSurge = 1 << 5,
        IsBandaging = 1 << 6,
        IsSliding = 1 << 7
    }

    /// <summary>
    /// Deterministic 30 Hz client movement input frame stored in the 64-tick ring buffer.
    /// </summary>
    public readonly struct CoopMovementInputFrame : IEquatable<CoopMovementInputFrame>
    {
        public uint Tick { get; }
        public float MoveX { get; }
        public float MoveZ { get; }
        public float YawDeg { get; }
        public float PitchDeg { get; }
        public CoopMovementInputFlags Flags { get; }
        public float DeltaTime { get; }
        public byte PresentationMeta { get; }

        public bool WantsSprint => (Flags & CoopMovementInputFlags.Sprint) != 0;
        public bool WantsJump => (Flags & CoopMovementInputFlags.Jump) != 0;
        public bool IsAiming => (Flags & CoopMovementInputFlags.Aiming) != 0;
        public bool IsDowned => (Flags & CoopMovementInputFlags.Downed) != 0;
        public bool HasOverdrive => (Flags & CoopMovementInputFlags.HasOverdrive) != 0;
        public bool HasPowerSurge => (Flags & CoopMovementInputFlags.HasPowerSurge) != 0;
        public bool IsBandaging => (Flags & CoopMovementInputFlags.IsBandaging) != 0;

        public byte WeaponIndex => (byte)(PresentationMeta & 0x07);
        public OverclockTier OverclockTier => (OverclockTier)((PresentationMeta >> 3) & 0x03);
        public bool IsFlashlightOn => (PresentationMeta & 0x20) != 0;
        public bool IsReloading => (PresentationMeta & 0x40) != 0;
        public bool IsCrouching => (PresentationMeta & 0x80) != 0;

        public CoopMovementInputFrame(
            uint tick,
            float moveX,
            float moveZ,
            float yawDeg,
            float pitchDeg,
            CoopMovementInputFlags flags,
            float deltaTime = CoopPredictionConstants.DefaultFixedDeltaTime,
            byte presentationMeta = 0)
        {
            Tick = tick;
            MoveX = ClampAxis(moveX);
            MoveZ = ClampAxis(moveZ);
            YawDeg = WrapYaw(yawDeg);
            PitchDeg = ClampPitch(pitchDeg);
            Flags = flags;
            DeltaTime = ClampDeltaTime(deltaTime);
            PresentationMeta = presentationMeta;
        }

        public static byte PackPresentationMeta(
            byte weaponIndex,
            OverclockTier overclockTier,
            bool isFlashlightOn,
            bool isReloading,
            bool isCrouching)
        {
            return (byte)((weaponIndex & 0x07)
                | (((int)overclockTier & 0x03) << 3)
                | (isFlashlightOn ? 0x20 : 0)
                | (isReloading ? 0x40 : 0)
                | (isCrouching ? 0x80 : 0));
        }

        public CoopMovementInputFrame WithAuthoritativeFlags(
            bool isDowned,
            bool hasOverdrive,
            bool hasPowerSurge,
            bool isBandaging,
            float fixedDeltaTime)
        {
            CoopMovementInputFlags clean = Flags & (CoopMovementInputFlags.Sprint | CoopMovementInputFlags.Jump | CoopMovementInputFlags.Aiming);
            if (isDowned) clean |= CoopMovementInputFlags.Downed;
            if (hasOverdrive) clean |= CoopMovementInputFlags.HasOverdrive;
            if (hasPowerSurge) clean |= CoopMovementInputFlags.HasPowerSurge;
            if (isBandaging) clean |= CoopMovementInputFlags.IsBandaging;

            return new CoopMovementInputFrame(
                Tick,
                MoveX,
                MoveZ,
                YawDeg,
                PitchDeg,
                clean,
                fixedDeltaTime,
                PresentationMeta);
        }

        public bool Equals(CoopMovementInputFrame other)
        {
            return Tick == other.Tick
                && MoveX.Equals(other.MoveX)
                && MoveZ.Equals(other.MoveZ)
                && YawDeg.Equals(other.YawDeg)
                && PitchDeg.Equals(other.PitchDeg)
                && Flags == other.Flags
                && DeltaTime.Equals(other.DeltaTime)
                && PresentationMeta == other.PresentationMeta;
        }

        public override bool Equals(object obj) => obj is CoopMovementInputFrame other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Tick.GetHashCode();
                hash = (hash * 397) ^ MoveX.GetHashCode();
                hash = (hash * 397) ^ MoveZ.GetHashCode();
                hash = (hash * 397) ^ YawDeg.GetHashCode();
                hash = (hash * 397) ^ PitchDeg.GetHashCode();
                hash = (hash * 397) ^ ((int)Flags);
                hash = (hash * 397) ^ DeltaTime.GetHashCode();
                hash = (hash * 397) ^ PresentationMeta;
                return hash;
            }
        }

        public static bool operator ==(CoopMovementInputFrame left, CoopMovementInputFrame right) => left.Equals(right);
        public static bool operator !=(CoopMovementInputFrame left, CoopMovementInputFrame right) => !left.Equals(right);

        private static float ClampAxis(float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v))
                return 0f;
            if (v < -1f) return -1f;
            if (v > 1f) return 1f;
            return v;
        }

        private static float WrapYaw(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg))
                return 0f;
            float w = deg % 360f;
            if (w < 0f) w += 360f;
            return w;
        }

        private static float ClampPitch(float deg)
        {
            if (float.IsNaN(deg))
                return 0f;
            if (float.IsPositiveInfinity(deg) || deg > 90f)
                return 90f;
            if (float.IsNegativeInfinity(deg) || deg < -90f)
                return -90f;
            return deg;
        }

        private static float ClampDeltaTime(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return CoopPredictionConstants.DefaultFixedDeltaTime;
            if (dt < 0.001f) return 0.001f;
            if (dt > 0.1f) return 0.1f;
            return dt;
        }
    }

    /// <summary>
    /// Deterministic player movement state snapshot stored alongside each predicted tick.
    /// </summary>
    public readonly struct CoopPredictedState : IEquatable<CoopPredictedState>
    {
        public uint Tick { get; }
        public Vec3 Position { get; }
        public Vec3 Velocity { get; }
        public float YawDeg { get; }
        public float PitchDeg { get; }
        public bool IsGrounded { get; }
        public bool IsSprinting { get; }
        public float Stamina { get; }
        public bool StaminaExhausted { get; }
        public float StaminaRegenDelay { get; }

        public CoopPredictedState(
            uint tick,
            Vec3 position,
            Vec3 velocity,
            float yawDeg,
            float pitchDeg,
            bool isGrounded,
            bool isSprinting,
            float stamina,
            bool staminaExhausted,
            float staminaRegenDelay)
        {
            Tick = tick;
            Position = SanitizeVec3(position);
            Velocity = SanitizeVec3(velocity);
            YawDeg = WrapYaw(yawDeg);
            PitchDeg = ClampPitch(pitchDeg);
            IsGrounded = isGrounded;
            IsSprinting = isSprinting;
            Stamina = ClampStamina(stamina);
            StaminaExhausted = Stamina <= 0f || (staminaExhausted && Stamina < CoopStaminaDomain.ResumeThreshold);
            StaminaRegenDelay = ClampRegenDelay(staminaRegenDelay);
        }

        public static CoopPredictedState CreateInitial(
            in Vec3 position,
            float yawDeg = 0f,
            float pitchDeg = 0f,
            bool isGrounded = true)
        {
            return new CoopPredictedState(
                0u,
                position,
                new Vec3(0f, 0f, 0f),
                yawDeg,
                pitchDeg,
                isGrounded,
                false,
                CoopStaminaDomain.MaxStamina,
                false,
                0f);
        }

        public CoopPredictedState WithAuthoritativePosition(
            uint tick,
            in Vec3 authPos,
            in Vec3 authVel,
            bool authGrounded,
            bool overrideVelAndGrounded)
        {
            return new CoopPredictedState(
                tick,
                authPos,
                overrideVelAndGrounded ? authVel : Velocity,
                YawDeg,
                PitchDeg,
                overrideVelAndGrounded ? authGrounded : IsGrounded,
                IsSprinting,
                Stamina,
                StaminaExhausted,
                StaminaRegenDelay);
        }

        public bool Equals(CoopPredictedState other)
        {
            return Tick == other.Tick
                && Position.Equals(other.Position)
                && Velocity.Equals(other.Velocity)
                && YawDeg.Equals(other.YawDeg)
                && PitchDeg.Equals(other.PitchDeg)
                && IsGrounded == other.IsGrounded
                && IsSprinting == other.IsSprinting
                && Stamina.Equals(other.Stamina)
                && StaminaExhausted == other.StaminaExhausted
                && StaminaRegenDelay.Equals(other.StaminaRegenDelay);
        }

        public override bool Equals(object obj) => obj is CoopPredictedState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Tick.GetHashCode();
                hash = (hash * 397) ^ Position.GetHashCode();
                hash = (hash * 397) ^ Velocity.GetHashCode();
                hash = (hash * 397) ^ YawDeg.GetHashCode();
                hash = (hash * 397) ^ PitchDeg.GetHashCode();
                hash = (hash * 397) ^ IsGrounded.GetHashCode();
                hash = (hash * 397) ^ IsSprinting.GetHashCode();
                hash = (hash * 397) ^ Stamina.GetHashCode();
                hash = (hash * 397) ^ StaminaExhausted.GetHashCode();
                hash = (hash * 397) ^ StaminaRegenDelay.GetHashCode();
                return hash;
            }
        }

        public static bool operator ==(CoopPredictedState left, CoopPredictedState right) => left.Equals(right);
        public static bool operator !=(CoopPredictedState left, CoopPredictedState right) => !left.Equals(right);

        private static Vec3 SanitizeVec3(in Vec3 v)
        {
            float x = (float.IsNaN(v.X) || float.IsInfinity(v.X)) ? 0f : v.X;
            float y = (float.IsNaN(v.Y) || float.IsInfinity(v.Y)) ? 0f : v.Y;
            float z = (float.IsNaN(v.Z) || float.IsInfinity(v.Z)) ? 0f : v.Z;
            return new Vec3(x, y, z);
        }

        private static float WrapYaw(float deg)
        {
            if (float.IsNaN(deg) || float.IsInfinity(deg))
                return 0f;
            float w = deg % 360f;
            if (w < 0f) w += 360f;
            return w;
        }

        private static float ClampPitch(float deg)
        {
            if (float.IsNaN(deg))
                return 0f;
            if (float.IsPositiveInfinity(deg) || deg > 90f)
                return 90f;
            if (float.IsNegativeInfinity(deg) || deg < -90f)
                return -90f;
            return deg;
        }

        private static float ClampStamina(float stamina)
        {
            if (float.IsNaN(stamina) || float.IsInfinity(stamina))
                return CoopStaminaDomain.MaxStamina;
            if (stamina < 0f) return 0f;
            if (stamina > CoopStaminaDomain.MaxStamina) return CoopStaminaDomain.MaxStamina;
            return stamina;
        }

        private static float ClampRegenDelay(float delay)
        {
            if (float.IsNaN(delay) || float.IsInfinity(delay) || delay < 0f)
                return 0f;
            if (delay > CoopStaminaDomain.RegenDelaySeconds)
                return CoopStaminaDomain.RegenDelaySeconds;
            return delay;
        }
    }

    /// <summary>
    /// Shared kinematic parameters matching CoopPlayerController movement &amp; Host speedhack bounds.
    /// </summary>
    public readonly struct CoopMovementTuning
    {
        public float WalkSpeed { get; }
        public float SprintMultiplier { get; }
        public float DownedSpeed { get; }
        public float Gravity { get; }
        public float JumpHeight { get; }
        public float GroundedStickVelocityY { get; }
        public float ArenaHalfExtentMeters { get; }
        public float MinY { get; }
        public float MaxY { get; }
        public float SpeedhackToleranceMultiplier { get; }
        public float MaxVerticalSpeedDownMps { get; }

        public float MaxVerticalSpeedUpMps => ComputeJumpVelocityY() * 1.15f;

        public static CoopMovementTuning Default => new CoopMovementTuning(
            walkSpeed: 5.4f,
            sprintMultiplier: 1.45f,
            downedSpeed: 1.1f,
            gravity: -22.0f,
            jumpHeight: 1.25f,
            groundedStickVelocityY: -2.0f,
            arenaHalfExtentMeters: CoopSnapshotCodec.ArenaHalfExtentMeters,
            minY: -32.0f,
            maxY: 48.0f,
            speedhackToleranceMultiplier: 1.05f,
            maxVerticalSpeedDownMps: 40.0f);

        public CoopMovementTuning(
            float walkSpeed,
            float sprintMultiplier,
            float downedSpeed,
            float gravity,
            float jumpHeight,
            float groundedStickVelocityY,
            float arenaHalfExtentMeters,
            float minY,
            float maxY,
            float speedhackToleranceMultiplier,
            float maxVerticalSpeedDownMps)
        {
            WalkSpeed = (float.IsNaN(walkSpeed) || walkSpeed <= 0f) ? 5.4f : walkSpeed;
            SprintMultiplier = (float.IsNaN(sprintMultiplier) || sprintMultiplier < 1f) ? 1.45f : sprintMultiplier;
            DownedSpeed = (float.IsNaN(downedSpeed) || downedSpeed <= 0f) ? 1.1f : downedSpeed;
            Gravity = (float.IsNaN(gravity) || gravity >= 0f) ? -22.0f : gravity;
            JumpHeight = (float.IsNaN(jumpHeight) || jumpHeight < 0f) ? 1.25f : jumpHeight;
            GroundedStickVelocityY = float.IsNaN(groundedStickVelocityY) ? -2.0f : groundedStickVelocityY;
            ArenaHalfExtentMeters = (float.IsNaN(arenaHalfExtentMeters) || arenaHalfExtentMeters <= 1f)
                ? CoopSnapshotCodec.ArenaHalfExtentMeters
                : arenaHalfExtentMeters;
            MinY = float.IsNaN(minY) ? -32.0f : minY;
            MaxY = (float.IsNaN(maxY) || maxY <= MinY) ? MinY + 80.0f : maxY;
            SpeedhackToleranceMultiplier = (float.IsNaN(speedhackToleranceMultiplier) || speedhackToleranceMultiplier < 1f)
                ? 1.05f
                : speedhackToleranceMultiplier;
            MaxVerticalSpeedDownMps = (float.IsNaN(maxVerticalSpeedDownMps) || maxVerticalSpeedDownMps <= 1f)
                ? 40.0f
                : maxVerticalSpeedDownMps;
        }

        public float ComputeMaxAllowedHorizontalSpeed(
            bool isDowned,
            bool hasOverdrive,
            bool isBandaging,
            bool isSprinting)
        {
            if (isDowned)
                return DownedSpeed;

            float speed = WalkSpeed;
            if (isSprinting)
                speed *= SprintMultiplier;
            if (hasOverdrive)
                speed *= BalanceCatalog.OverdriveMoveSpeedMultiplier;
            if (isBandaging)
                speed *= BalanceCatalog.BandageMoveSpeedMultiplier;
            return speed;
        }

        public float ComputeJumpVelocityY()
        {
            return (float)Math.Sqrt(JumpHeight * -2.0 * Gravity);
        }
    }

    /// <summary>
    /// Pre-allocated 64-slot ring buffer storing predicted inputs and states indexed by (tick &amp; 63).
    /// Zero heap allocations after construction (S022 WP-01).
    /// </summary>
    public sealed class CoopPredictionRingBuffer
    {
        private readonly CoopMovementInputFrame[] _inputs = new CoopMovementInputFrame[CoopPredictionConstants.RingBufferCapacity];
        private readonly CoopPredictedState[] _states = new CoopPredictedState[CoopPredictionConstants.RingBufferCapacity];
        private readonly uint[] _ticks = new uint[CoopPredictionConstants.RingBufferCapacity];
        private readonly bool[] _occupied = new bool[CoopPredictionConstants.RingBufferCapacity];

        public int Capacity => CoopPredictionConstants.RingBufferCapacity;
        public int Count { get; private set; }
        public uint LatestTick { get; private set; }
        public uint OldestBufferedTick { get; private set; }
        public uint LastAcknowledgedTick { get; private set; }
        public long OverwriteCount { get; private set; }

        public void Record(in CoopMovementInputFrame input, in CoopPredictedState state)
        {
            if (input.Tick == 0u)
                return;

            int slot = (int)(input.Tick & CoopPredictionConstants.RingBufferMask);
            if (_occupied[slot])
            {
                if (_ticks[slot] != input.Tick)
                    OverwriteCount++;
            }
            else
            {
                _occupied[slot] = true;
                Count++;
            }

            _ticks[slot] = input.Tick;
            _inputs[slot] = input;
            _states[slot] = state;

            if (input.Tick > LatestTick)
                LatestTick = input.Tick;

            RecomputeOldestBufferedTick();
        }

        public bool TryGet(uint tick, out CoopMovementInputFrame input, out CoopPredictedState state)
        {
            if (tick == 0u)
            {
                input = default;
                state = default;
                return false;
            }

            int slot = (int)(tick & CoopPredictionConstants.RingBufferMask);
            if (!_occupied[slot] || _ticks[slot] != tick)
            {
                input = default;
                state = default;
                return false;
            }

            input = _inputs[slot];
            state = _states[slot];
            return true;
        }

        public bool TryGetInput(uint tick, out CoopMovementInputFrame input)
        {
            if (TryGet(tick, out input, out _))
                return true;
            input = default;
            return false;
        }

        public bool TryGetState(uint tick, out CoopPredictedState state)
        {
            if (TryGet(tick, out _, out state))
                return true;
            state = default;
            return false;
        }

        public bool TryUpdateState(uint tick, in CoopPredictedState state)
        {
            if (tick == 0u)
                return false;

            int slot = (int)(tick & CoopPredictionConstants.RingBufferMask);
            if (!_occupied[slot] || _ticks[slot] != tick)
                return false;

            _states[slot] = state;
            return true;
        }

        public int CollectRecentInputs(
            Span<CoopMovementInputFrame> destination,
            int maxCount = CoopPredictionConstants.RedundantInputFrames)
        {
            if (Count == 0 || LatestTick == 0u || destination.Length == 0 || maxCount <= 0)
                return 0;

            int limit = Math.Min(maxCount, Math.Min(destination.Length, CoopPredictionConstants.RingBufferCapacity));
            uint minScanTick = LatestTick >= (uint)(CoopPredictionConstants.RingBufferCapacity - 1)
                ? LatestTick - (uint)(CoopPredictionConstants.RingBufferCapacity - 1)
                : 1u;

            // Collect newest up to `limit` frames in descending scan, then reverse into strictly ascending order.
            int collected = 0;
            for (uint t = LatestTick; t >= minScanTick && collected < limit; t--)
            {
                if (TryGetInput(t, out CoopMovementInputFrame frame))
                {
                    destination[collected] = frame;
                    collected++;
                }

                if (t == 1u)
                    break;
            }

            for (int left = 0, right = collected - 1; left < right; left++, right--)
            {
                CoopMovementInputFrame tmp = destination[left];
                destination[left] = destination[right];
                destination[right] = tmp;
            }

            return collected;
        }

        public int CollectUnacknowledgedInputs(uint ackTick, Span<CoopMovementInputFrame> destination)
        {
            if (Count == 0 || LatestTick <= ackTick || destination.Length == 0)
                return 0;

            uint startTick = ackTick + 1u;
            uint minWindowTick = LatestTick >= (uint)(CoopPredictionConstants.RingBufferCapacity - 1)
                ? LatestTick - (uint)(CoopPredictionConstants.RingBufferCapacity - 1)
                : 1u;
            if (startTick < minWindowTick)
                startTick = minWindowTick;

            int written = 0;
            for (uint t = startTick; t <= LatestTick && written < destination.Length; t++)
            {
                if (TryGetInput(t, out CoopMovementInputFrame frame))
                {
                    destination[written] = frame;
                    written++;
                }

                if (t == uint.MaxValue)
                    break;
            }

            return written;
        }

        public int PruneBefore(uint keepFromTickInclusive)
        {
            int removed = 0;
            for (int i = 0; i < CoopPredictionConstants.RingBufferCapacity; i++)
            {
                if (_occupied[i] && _ticks[i] < keepFromTickInclusive)
                {
                    _occupied[i] = false;
                    _ticks[i] = 0u;
                    _inputs[i] = default;
                    _states[i] = default;
                    Count--;
                    removed++;
                }
            }

            if (keepFromTickInclusive > 0u)
            {
                uint acked = keepFromTickInclusive - 1u;
                if (acked > LastAcknowledgedTick)
                    LastAcknowledgedTick = acked;
            }

            RecomputeOldestBufferedTick();
            return removed;
        }

        public bool TryResolveAckTickFromLowByte(byte ackTickLow, out uint resolvedAckTick)
        {
            resolvedAckTick = 0u;
            if (LatestTick == 0u)
                return false;

            uint minWindowTick = LatestTick >= (uint)(CoopPredictionConstants.RingBufferCapacity - 1)
                ? LatestTick - (uint)(CoopPredictionConstants.RingBufferCapacity - 1)
                : 1u;

            // Scan descending across the 64-tick window; since 64 < 256, low-byte matching is unambiguous.
            for (uint t = LatestTick; t >= minWindowTick; t--)
            {
                if ((byte)(t & 0xFFu) == ackTickLow)
                {
                    resolvedAckTick = t;
                    return true;
                }

                if (t == 1u)
                    break;
            }

            return false;
        }

        public void Clear()
        {
            Array.Clear(_occupied, 0, _occupied.Length);
            Array.Clear(_ticks, 0, _ticks.Length);
            Array.Clear(_inputs, 0, _inputs.Length);
            Array.Clear(_states, 0, _states.Length);
            Count = 0;
            LatestTick = 0u;
            OldestBufferedTick = 0u;
            LastAcknowledgedTick = 0u;
            OverwriteCount = 0L;
        }

        private void RecomputeOldestBufferedTick()
        {
            if (Count == 0)
            {
                OldestBufferedTick = 0u;
                return;
            }

            uint oldest = uint.MaxValue;
            for (int i = 0; i < CoopPredictionConstants.RingBufferCapacity; i++)
            {
                if (_occupied[i] && _ticks[i] < oldest)
                    oldest = _ticks[i];
            }

            OldestBufferedTick = oldest == uint.MaxValue ? 0u : oldest;
        }
    }

    /// <summary>
    /// Zero-allocation little-endian redundant 3-frame input packet codec (max 42 B = ~1.23 KB/s @ 30 Hz).
    /// Survives up to 2 consecutive dropped packets cleanly (S022 WP-02).
    /// </summary>
    public static class CoopMovementInputPacketCodec
    {
        public const int HeaderBytes = 6;
        public const int FrameStrideBytes = 12;
        public const int MaxFramesPerPacket = CoopPredictionConstants.RedundantInputFrames;
        public const int MaxPacketBytes = HeaderBytes + MaxFramesPerPacket * FrameStrideBytes; // 42 bytes

        private const byte Magic0 = (byte)'L';
        private const byte Magic1 = (byte)'I';
        private const byte ProtocolVersion = 1;

        public static CoopMovementInputFrame QuantizeFrame(in CoopMovementInputFrame raw)
        {
            sbyte qx = QuantizeAxis(raw.MoveX);
            sbyte qz = QuantizeAxis(raw.MoveZ);
            ushort qYaw = QuantizeYaw16(raw.YawDeg);
            short qPitch = QuantizePitch16(raw.PitchDeg);

            return new CoopMovementInputFrame(
                raw.Tick,
                DequantizeAxis(qx),
                DequantizeAxis(qz),
                DequantizeYaw16(qYaw),
                DequantizePitch16(qPitch),
                raw.Flags,
                raw.DeltaTime,
                raw.PresentationMeta);
        }

        public static bool TryEncodePacket(
            byte playerSlot,
            ReadOnlySpan<CoopMovementInputFrame> framesAscending,
            Span<byte> destination,
            out int bytesWritten)
        {
            bytesWritten = 0;
            if (playerSlot < 1 || playerSlot > CoopSnapshotCodec.MaxPlayers)
                return false;

            int frameCount = framesAscending.Length;
            if (frameCount < 1 || frameCount > MaxFramesPerPacket)
                return false;

            int totalBytes = HeaderBytes + frameCount * FrameStrideBytes;
            if (destination.Length < totalBytes)
                return false;

            uint prevTick = 0u;
            for (int i = 0; i < frameCount; i++)
            {
                uint tick = framesAscending[i].Tick;
                if (tick == 0u || (i > 0 && tick <= prevTick))
                    return false;
                prevTick = tick;
            }

            int o = 0;
            destination[o++] = Magic0;
            destination[o++] = Magic1;
            destination[o++] = ProtocolVersion;
            destination[o++] = playerSlot;
            destination[o++] = (byte)frameCount;
            destination[o++] = 0; // reserved flags

            for (int i = 0; i < frameCount; i++)
            {
                CoopMovementInputFrame f = framesAscending[i];
                WriteUInt32(destination, ref o, f.Tick);
                destination[o++] = unchecked((byte)QuantizeAxis(f.MoveX));
                destination[o++] = unchecked((byte)QuantizeAxis(f.MoveZ));
                WriteUInt16(destination, ref o, QuantizeYaw16(f.YawDeg));
                WriteInt16(destination, ref o, QuantizePitch16(f.PitchDeg));
                destination[o++] = (byte)f.Flags;
                destination[o++] = f.PresentationMeta;
            }

            bytesWritten = o;
            return true;
        }

        public static bool TryDecodePacket(
            ReadOnlySpan<byte> source,
            out byte playerSlot,
            Span<CoopMovementInputFrame> framesOut,
            out int frameCount)
        {
            playerSlot = 0;
            frameCount = 0;

            if (source.Length < HeaderBytes)
                return false;

            if (source[0] != Magic0 || source[1] != Magic1 || source[2] != ProtocolVersion)
                return false;

            byte slot = source[3];
            int count = source[4];
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return false;
            if (count < 1 || count > MaxFramesPerPacket || framesOut.Length < count)
                return false;

            int expectedLen = HeaderBytes + count * FrameStrideBytes;
            if (source.Length < expectedLen)
                return false;

            int o = HeaderBytes;
            uint prevTick = 0u;
            for (int i = 0; i < count; i++)
            {
                uint tick = ReadUInt32(source, ref o);
                if (tick == 0u || (i > 0 && tick <= prevTick))
                    return false;
                prevTick = tick;

                sbyte qx = unchecked((sbyte)source[o++]);
                sbyte qz = unchecked((sbyte)source[o++]);
                ushort qYaw = ReadUInt16(source, ref o);
                short qPitch = ReadInt16(source, ref o);
                var flags = (CoopMovementInputFlags)source[o++];
                byte presentationMeta = source[o++];

                framesOut[i] = new CoopMovementInputFrame(
                    tick,
                    DequantizeAxis(qx),
                    DequantizeAxis(qz),
                    DequantizeYaw16(qYaw),
                    DequantizePitch16(qPitch),
                    flags,
                    CoopPredictionConstants.DefaultFixedDeltaTime,
                    presentationMeta);
            }

            playerSlot = slot;
            frameCount = count;
            return true;
        }

        private static sbyte QuantizeAxis(float axis)
        {
            if (float.IsNaN(axis) || float.IsInfinity(axis))
                return 0;
            float clamped = Math.Max(-1f, Math.Min(1f, axis));
            return (sbyte)Math.Round(clamped * 127f);
        }

        private static float DequantizeAxis(sbyte q) => q / 127f;

        private static ushort QuantizeYaw16(float yawDeg)
        {
            if (float.IsNaN(yawDeg) || float.IsInfinity(yawDeg))
                return 0;
            float wrapped = yawDeg % 360f;
            if (wrapped < 0f) wrapped += 360f;
            return (ushort)Math.Round((wrapped / 360f) * 65535f);
        }

        private static float DequantizeYaw16(ushort q) => (q / 65535f) * 360f;

        private static short QuantizePitch16(float pitchDeg)
        {
            if (float.IsNaN(pitchDeg))
                return 0;
            float clamped = Math.Max(-90f, Math.Min(90f, pitchDeg));
            return (short)Math.Round((clamped / 90f) * 32767f);
        }

        private static float DequantizePitch16(short q) => (q / 32767f) * 90f;

        private static void WriteUInt32(Span<byte> buf, ref int o, uint v)
        {
            buf[o++] = (byte)(v & 0xFFu);
            buf[o++] = (byte)((v >> 8) & 0xFFu);
            buf[o++] = (byte)((v >> 16) & 0xFFu);
            buf[o++] = (byte)((v >> 24) & 0xFFu);
        }

        private static uint ReadUInt32(ReadOnlySpan<byte> buf, ref int o)
        {
            uint v = (uint)buf[o]
                | ((uint)buf[o + 1] << 8)
                | ((uint)buf[o + 2] << 16)
                | ((uint)buf[o + 3] << 24);
            o += 4;
            return v;
        }

        private static void WriteUInt16(Span<byte> buf, ref int o, ushort v)
        {
            buf[o++] = (byte)(v & 0xFFu);
            buf[o++] = (byte)((v >> 8) & 0xFFu);
        }

        private static ushort ReadUInt16(ReadOnlySpan<byte> buf, ref int o)
        {
            ushort v = (ushort)(buf[o] | (buf[o + 1] << 8));
            o += 2;
            return v;
        }

        private static void WriteInt16(Span<byte> buf, ref int o, short v)
        {
            buf[o++] = (byte)(v & 0xFF);
            buf[o++] = (byte)((v >> 8) & 0xFF);
        }

        private static short ReadInt16(ReadOnlySpan<byte> buf, ref int o)
        {
            short v = (short)(buf[o] | (buf[o + 1] << 8));
            o += 2;
            return v;
        }
    }

    public readonly struct CoopSpeedClampResult
    {
        public bool WasHorizontalClamped { get; }
        public bool WasVerticalClamped { get; }
        public bool WasBoundsClamped { get; }
        public float RequestedHorizontalSpeedMps { get; }
        public float AllowedHorizontalSpeedMps { get; }

        public bool AnyClamped => WasHorizontalClamped || WasVerticalClamped || WasBoundsClamped;

        public CoopSpeedClampResult(
            bool wasHorizontalClamped,
            bool wasVerticalClamped,
            bool wasBoundsClamped,
            float requestedHorizontalSpeedMps,
            float allowedHorizontalSpeedMps)
        {
            WasHorizontalClamped = wasHorizontalClamped;
            WasVerticalClamped = wasVerticalClamped;
            WasBoundsClamped = wasBoundsClamped;
            RequestedHorizontalSpeedMps = requestedHorizontalSpeedMps;
            AllowedHorizontalSpeedMps = allowedHorizontalSpeedMps;
        }
    }

    /// <summary>
    /// Deterministic player kinematic integrator matching CoopPlayerController + CoopStaminaDomain
    /// and enforcing Host anti-speedhack / arena bounds clamping (S022 WP-03).
    /// </summary>
    public static class CoopPlayerKinematicSimulator
    {
        private const float DegToRad = (float)(Math.PI / 180.0);

        public static CoopPredictedState Step(
            in CoopPredictedState previous,
            in CoopMovementInputFrame input,
            in CoopMovementTuning tuning,
            in Vec3 externalKnockback = default,
            float floorHeightY = 0f,
            bool enforceFloorClamp = true)
        {
            return StepWithDiagnostics(
                in previous,
                in input,
                in tuning,
                in externalKnockback,
                floorHeightY,
                enforceFloorClamp,
                out _);
        }

        public static CoopPredictedState StepWithDiagnostics(
            in CoopPredictedState previous,
            in CoopMovementInputFrame input,
            in CoopMovementTuning tuning,
            in Vec3 externalKnockback,
            float floorHeightY,
            bool enforceFloorClamp,
            out CoopSpeedClampResult clampResult)
        {
            float dt = input.DeltaTime > 0f ? input.DeltaTime : CoopPredictionConstants.DefaultFixedDeltaTime;

            float yawRad = input.YawDeg * DegToRad;
            float sinYaw = (float)Math.Sin(yawRad);
            float cosYaw = (float)Math.Cos(yawRad);

            // Unity Y-up left-handed basis: forward = (sin(yaw), 0, cos(yaw)), right = (cos(yaw), 0, -sin(yaw)).
            float wishX = cosYaw * input.MoveX + sinYaw * input.MoveZ;
            float wishZ = -sinYaw * input.MoveX + cosYaw * input.MoveZ;
            float wishSq = wishX * wishX + wishZ * wishZ;
            if (wishSq > 1f)
            {
                float invLen = 1f / (float)Math.Sqrt(wishSq);
                wishX *= invLen;
                wishZ *= invLen;
            }

            float stamina = previous.Stamina;
            bool exhausted = previous.StaminaExhausted;
            float regenDelay = previous.StaminaRegenDelay;

            bool canSprint = !exhausted && stamina > 0f;
            bool isSprinting = !input.IsDowned && canSprint && input.WantsSprint && input.MoveZ > 0.2f && !input.IsAiming;

            float speed = tuning.ComputeMaxAllowedHorizontalSpeed(
                input.IsDowned,
                input.HasOverdrive,
                input.IsBandaging,
                isSprinting);

            float horizVx = wishX * speed;
            float horizVz = wishZ * speed;

            float velY = previous.Velocity.Y;
            if (previous.IsGrounded && velY < 0f)
                velY = tuning.GroundedStickVelocityY;

            if (!input.IsDowned && previous.IsGrounded && input.WantsJump && stamina >= CoopStaminaDomain.JumpCost)
            {
                stamina = Math.Max(0f, stamina - CoopStaminaDomain.JumpCost);
                regenDelay = CoopStaminaDomain.RegenDelaySeconds;
                if (stamina <= 0f)
                {
                    stamina = 0f;
                    exhausted = true;
                }
                velY = tuning.ComputeJumpVelocityY();
            }

            StepStamina(
                dt,
                isSprinting,
                input.HasOverdrive,
                input.HasPowerSurge,
                ref stamina,
                ref exhausted,
                ref regenDelay);

            velY += tuning.Gravity * dt;

            float kbX = (float.IsNaN(externalKnockback.X) || float.IsInfinity(externalKnockback.X)) ? 0f : externalKnockback.X;
            float kbY = (float.IsNaN(externalKnockback.Y) || float.IsInfinity(externalKnockback.Y)) ? 0f : externalKnockback.Y;
            float kbZ = (float.IsNaN(externalKnockback.Z) || float.IsInfinity(externalKnockback.Z)) ? 0f : externalKnockback.Z;

            float totalVx = horizVx + kbX;
            float totalVy = velY + kbY;
            float totalVz = horizVz + kbZ;

            Vec3 proposedPos = new Vec3(
                previous.Position.X + totalVx * dt,
                previous.Position.Y + totalVy * dt,
                previous.Position.Z + totalVz * dt);

            float kbHorizSpeed = (float)Math.Sqrt(kbX * kbX + kbZ * kbZ);
            Vec3 clampedPos = ValidateAndClampMove(
                previous.Position,
                proposedPos,
                dt,
                speed,
                kbHorizSpeed,
                in tuning,
                out clampResult);

            bool grounded = false;
            if (enforceFloorClamp && clampedPos.Y <= floorHeightY)
            {
                clampedPos = new Vec3(clampedPos.X, floorHeightY, clampedPos.Z);
                if (totalVy < 0f)
                    totalVy = tuning.GroundedStickVelocityY;
                grounded = true;
            }

            Vec3 finalVel = new Vec3(
                (clampedPos.X - previous.Position.X) / dt,
                totalVy,
                (clampedPos.Z - previous.Position.Z) / dt);

            return new CoopPredictedState(
                input.Tick,
                clampedPos,
                finalVel,
                input.YawDeg,
                input.PitchDeg,
                grounded,
                isSprinting,
                stamina,
                exhausted,
                regenDelay);
        }

        public static Vec3 ValidateAndClampMove(
            in Vec3 previousPos,
            in Vec3 proposedPos,
            float dt,
            float maxAllowedHorizontalSpeed,
            float externalKnockbackHorizSpeed,
            in CoopMovementTuning tuning,
            out CoopSpeedClampResult clampResult)
        {
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0.0001f)
                ? CoopPredictionConstants.DefaultFixedDeltaTime
                : dt;

            float allowedSpeed = Math.Max(0f, maxAllowedHorizontalSpeed) * tuning.SpeedhackToleranceMultiplier
                + Math.Max(0f, externalKnockbackHorizSpeed);

            float dx = proposedPos.X - previousPos.X;
            float dz = proposedPos.Z - previousPos.Z;
            float dy = proposedPos.Y - previousPos.Y;

            float horizDist = (float)Math.Sqrt(dx * dx + dz * dz);
            float requestedHorizSpeed = horizDist / safeDt;
            float maxHorizDist = allowedSpeed * safeDt;

            bool horizClamped = false;
            if (horizDist > maxHorizDist && horizDist > 1e-6f)
            {
                float scale = maxHorizDist / horizDist;
                dx *= scale;
                dz *= scale;
                horizClamped = true;
            }

            bool vertClamped = false;
            float maxUpDelta = tuning.MaxVerticalSpeedUpMps * safeDt;
            float maxDownDelta = tuning.MaxVerticalSpeedDownMps * safeDt;
            if (dy > maxUpDelta)
            {
                dy = maxUpDelta;
                vertClamped = true;
            }
            else if (dy < -maxDownDelta)
            {
                dy = -maxDownDelta;
                vertClamped = true;
            }

            float nextX = previousPos.X + dx;
            float nextY = previousPos.Y + dy;
            float nextZ = previousPos.Z + dz;

            bool boundsClamped = false;
            float half = tuning.ArenaHalfExtentMeters;
            if (nextX < -half) { nextX = -half; boundsClamped = true; }
            else if (nextX > half) { nextX = half; boundsClamped = true; }

            if (nextZ < -half) { nextZ = -half; boundsClamped = true; }
            else if (nextZ > half) { nextZ = half; boundsClamped = true; }

            if (nextY < tuning.MinY) { nextY = tuning.MinY; boundsClamped = true; }
            else if (nextY > tuning.MaxY) { nextY = tuning.MaxY; boundsClamped = true; }

            clampResult = new CoopSpeedClampResult(
                horizClamped,
                vertClamped,
                boundsClamped,
                requestedHorizSpeed,
                allowedSpeed);

            return new Vec3(nextX, nextY, nextZ);
        }

        private static void StepStamina(
            float dt,
            bool isSprinting,
            bool hasOverdrive,
            bool hasPowerSurge,
            ref float stamina,
            ref bool exhausted,
            ref float regenDelay)
        {
            if (dt <= 0f)
                return;

            if (isSprinting && !exhausted && stamina > 0f)
            {
                float drain = Math.Min(stamina, CoopStaminaDomain.SprintDrainPerSecond * dt);
                if (drain > 0f)
                {
                    stamina = Math.Max(0f, stamina - drain);
                    regenDelay = CoopStaminaDomain.RegenDelaySeconds;
                    if (stamina <= 0f)
                    {
                        stamina = 0f;
                        exhausted = true;
                    }
                }
                return;
            }

            float delayed = Math.Min(dt, regenDelay);
            regenDelay = Math.Max(0f, regenDelay - delayed);
            float regenDt = dt - delayed;
            if (regenDt > 0f)
            {
                float rate = hasOverdrive
                    ? CoopStaminaDomain.BaseRegenPerSecond * CoopStaminaDomain.OverdriveRegenMultiplier
                    : CoopStaminaDomain.BaseRegenPerSecond;
                if (hasPowerSurge)
                    rate *= BalanceCatalog.PowerSurgeStaminaRegenMultiplier;
                stamina = Math.Min(CoopStaminaDomain.MaxStamina, stamina + rate * regenDt);
                if (stamina >= CoopStaminaDomain.ResumeThreshold)
                    exhausted = false;
            }
        }
    }

    public delegate CoopPredictedState AuthoritativeKinematicStepper(
        int slot,
        in CoopPredictedState previous,
        in CoopMovementInputFrame sanitizedInput,
        in CoopMovementTuning tuning,
        in Vec3 externalKnockback);

    /// <summary>
    /// Host-authoritative movement simulation, redundant frame deduplication, and anti-speedhack clamp
    /// across player slots 1..4 (S022 WP-03). Zero steady-state heap allocations.
    /// </summary>
    public readonly struct CoopRemotePlayerHostState
    {
        public byte Slot { get; }
        public Vec3 Position { get; }
        public float YawDeg { get; }
        public float PitchDeg { get; }
        public PlayerSnapshotStance Stance { get; }
        public byte WeaponIndex { get; }
        public OverclockTier OverclockTier { get; }
        public PlayerSnapshotFlags Flags { get; }
        public uint LastProcessedInputTick { get; }
        public bool IsGrounded { get; }
        public bool IsSprinting { get; }

        public CoopRemotePlayerHostState(
            byte slot,
            Vec3 position,
            float yawDeg,
            float pitchDeg,
            PlayerSnapshotStance stance,
            byte weaponIndex,
            OverclockTier overclockTier,
            PlayerSnapshotFlags flags,
            uint lastProcessedInputTick,
            bool isGrounded,
            bool isSprinting)
        {
            Slot = slot;
            Position = position;
            YawDeg = yawDeg;
            PitchDeg = pitchDeg;
            Stance = stance;
            WeaponIndex = weaponIndex;
            OverclockTier = overclockTier;
            Flags = flags;
            LastProcessedInputTick = lastProcessedInputTick;
            IsGrounded = isGrounded;
            IsSprinting = isSprinting;
        }
    }

    public sealed class CoopHostMovementAuthority
    {
        private struct SlotAuthorityRecord
        {
            public bool IsRegistered;
            public CoopPredictedState AuthoritativeState;
            public uint LastProcessedInputTick;
            public float FloorHeightY;
            public Vec3 ExternalKnockback;
            public bool AuthoritativeDowned;
            public bool AuthoritativeHasOverdrive;
            public bool AuthoritativeHasPowerSurge;
            public bool AuthoritativeIsBandaging;
            public bool LastIsAiming;
            public bool LastIsCrouching;
            public bool LastIsFlashlightOn;
            public bool LastIsReloading;
            public byte LastWeaponIndex;
            public OverclockTier LastClientOverclockTier;
            public bool AuthoritativeIsBleeding;
            public long InputsProcessedCount;
            public long DuplicateOrStaleFramesRejected;
            public long SpeedViolationCount;
            public long SpoofedSlotRejectedCount;
        }

        private readonly SlotAuthorityRecord[] _slots = new SlotAuthorityRecord[CoopSnapshotCodec.MaxPlayers];
        private readonly CoopMovementInputFrame[] _decodeScratch =
            new CoopMovementInputFrame[CoopMovementInputPacketCodec.MaxFramesPerPacket];

        public CoopMovementTuning Tuning { get; set; }

        public CoopHostMovementAuthority()
            : this(CoopMovementTuning.Default)
        {
        }

        public CoopHostMovementAuthority(CoopMovementTuning tuning)
        {
            Tuning = tuning;
        }

        public void RegisterSlot(int slot, in Vec3 spawnPosition, float spawnYawDeg = 0f, float floorHeightY = 0f)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            int idx = slot - 1;
            _slots[idx] = new SlotAuthorityRecord
            {
                IsRegistered = true,
                AuthoritativeState = CoopPredictedState.CreateInitial(in spawnPosition, spawnYawDeg, 0f, isGrounded: true),
                LastProcessedInputTick = 0u,
                FloorHeightY = floorHeightY,
                ExternalKnockback = default
            };
        }

        public void UnregisterSlot(int slot)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            _slots[slot - 1] = default;
        }

        public bool IsSlotRegistered(int slot)
        {
            return slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers && _slots[slot - 1].IsRegistered;
        }

        public void SetAuthoritativeModifiers(
            int slot,
            bool isDowned,
            bool hasOverdrive,
            bool hasPowerSurge,
            bool isBandaging)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            ref SlotAuthorityRecord rec = ref _slots[slot - 1];
            if (!rec.IsRegistered)
                return;

            rec.AuthoritativeDowned = isDowned;
            rec.AuthoritativeHasOverdrive = hasOverdrive;
            rec.AuthoritativeHasPowerSurge = hasPowerSurge;
            rec.AuthoritativeIsBandaging = isBandaging;
        }

        public void SetAuthoritativeBleeding(int slot, bool isBleeding)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            ref SlotAuthorityRecord rec = ref _slots[slot - 1];
            if (!rec.IsRegistered)
                return;

            rec.AuthoritativeIsBleeding = isBleeding;
        }

        public void SetExternalKnockback(int slot, in Vec3 knockbackVelocity)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            ref SlotAuthorityRecord rec = ref _slots[slot - 1];
            if (!rec.IsRegistered)
                return;

            rec.ExternalKnockback = knockbackVelocity;
        }

        public void SetAuthoritativeStateDirect(int slot, in CoopPredictedState state, uint lastProcessedInputTick)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            ref SlotAuthorityRecord rec = ref _slots[slot - 1];
            if (!rec.IsRegistered)
                return;

            rec.AuthoritativeState = state;
            if (lastProcessedInputTick > rec.LastProcessedInputTick)
                rec.LastProcessedInputTick = lastProcessedInputTick;
        }

        public bool ProcessRedundantInputPacket(
            int authenticatedSlot,
            ReadOnlySpan<byte> packetBytes,
            out int framesApplied,
            AuthoritativeKinematicStepper customStepper = null)
        {
            framesApplied = 0;
            if (authenticatedSlot < 1 || authenticatedSlot > CoopSnapshotCodec.MaxPlayers)
                return false;

            ref SlotAuthorityRecord rec = ref _slots[authenticatedSlot - 1];
            if (!rec.IsRegistered)
                return false;

            if (!CoopMovementInputPacketCodec.TryDecodePacket(
                packetBytes,
                out byte packetSlot,
                _decodeScratch,
                out int frameCount))
            {
                return false;
            }

            if (packetSlot != authenticatedSlot)
            {
                rec.SpoofedSlotRejectedCount++;
                return false;
            }

            for (int i = 0; i < frameCount; i++)
            {
                CoopMovementInputFrame rawFrame = _decodeScratch[i];
                if (rawFrame.Tick <= rec.LastProcessedInputTick)
                {
                    rec.DuplicateOrStaleFramesRejected++;
                    continue;
                }

                // Always enforce Host-owned modifiers and fixed server delta-time (anti-speedhack).
                CoopMovementInputFrame sanitized = rawFrame.WithAuthoritativeFlags(
                    rec.AuthoritativeDowned,
                    rec.AuthoritativeHasOverdrive,
                    rec.AuthoritativeHasPowerSurge,
                    rec.AuthoritativeIsBandaging,
                    CoopSnapshotCodec.FixedTickStepSeconds);

                CoopPredictedState prev = rec.AuthoritativeState;
                CoopPredictedState next;
                if (customStepper != null)
                {
                    next = customStepper(authenticatedSlot, in prev, in sanitized, Tuning, in rec.ExternalKnockback);
                    float maxSpeed = Tuning.ComputeMaxAllowedHorizontalSpeed(
                        sanitized.IsDowned,
                        sanitized.HasOverdrive,
                        sanitized.IsBandaging,
                        next.IsSprinting);
                    float kbSpeed = (float)Math.Sqrt(
                        rec.ExternalKnockback.X * rec.ExternalKnockback.X +
                        rec.ExternalKnockback.Z * rec.ExternalKnockback.Z);
                    Vec3 clampedPos = CoopPlayerKinematicSimulator.ValidateAndClampMove(
                        prev.Position,
                        next.Position,
                        CoopSnapshotCodec.FixedTickStepSeconds,
                        maxSpeed,
                        kbSpeed,
                        Tuning,
                        out CoopSpeedClampResult clampResult);
                    if (clampResult.AnyClamped)
                    {
                        rec.SpeedViolationCount++;
                        next = next.WithAuthoritativePosition(
                            sanitized.Tick,
                            in clampedPos,
                            next.Velocity,
                            next.IsGrounded,
                            overrideVelAndGrounded: false);
                    }
                }
                else
                {
                    next = CoopPlayerKinematicSimulator.StepWithDiagnostics(
                        in prev,
                        in sanitized,
                        Tuning,
                        in rec.ExternalKnockback,
                        rec.FloorHeightY,
                        enforceFloorClamp: true,
                        out CoopSpeedClampResult clampResult);
                    if (clampResult.AnyClamped)
                        rec.SpeedViolationCount++;
                }

                rec.AuthoritativeState = next;
                rec.LastProcessedInputTick = sanitized.Tick;
                rec.LastIsAiming = rawFrame.IsAiming;
                rec.LastIsCrouching = rawFrame.IsCrouching;
                rec.LastIsFlashlightOn = rawFrame.IsFlashlightOn;
                rec.LastIsReloading = rawFrame.IsReloading;
                rec.LastWeaponIndex = rawFrame.WeaponIndex;
                rec.LastClientOverclockTier = rawFrame.OverclockTier;
                rec.InputsProcessedCount++;
                framesApplied++;
            }

            return true;
        }

        public bool TryGetAuthoritativeState(int slot, out CoopPredictedState state, out uint lastProcessedInputTick)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
            {
                state = default;
                lastProcessedInputTick = 0u;
                return false;
            }

            ref readonly SlotAuthorityRecord rec = ref _slots[slot - 1];
            if (!rec.IsRegistered)
            {
                state = default;
                lastProcessedInputTick = 0u;
                return false;
            }

            state = rec.AuthoritativeState;
            lastProcessedInputTick = rec.LastProcessedInputTick;
            return true;
        }

        public bool TryGetRemoteHostState(int slot, out CoopRemotePlayerHostState state)
        {
            if (!IsSlotRegistered(slot))
            {
                state = default;
                return false;
            }

            ref readonly SlotAuthorityRecord rec = ref _slots[slot - 1];
            PlayerSnapshotStance stance;
            if (!rec.AuthoritativeState.IsGrounded)
                stance = PlayerSnapshotStance.Airborne;
            else if (rec.LastIsCrouching && !rec.AuthoritativeState.IsSprinting)
                stance = PlayerSnapshotStance.Crouching;
            else if (rec.AuthoritativeState.IsSprinting)
                stance = PlayerSnapshotStance.Sprinting;
            else
                stance = PlayerSnapshotStance.Standing;

            PlayerSnapshotFlags flags = PlayerSnapshotFlags.None;
            if (rec.AuthoritativeDowned) flags |= PlayerSnapshotFlags.Downed;
            if (rec.AuthoritativeIsBleeding) flags |= PlayerSnapshotFlags.Bleeding;
            if (rec.LastIsFlashlightOn) flags |= PlayerSnapshotFlags.Flashlight;
            if (rec.LastIsAiming) flags |= PlayerSnapshotFlags.Ads;
            if (rec.LastIsReloading) flags |= PlayerSnapshotFlags.Reloading;

            switch (stance)
            {
                case PlayerSnapshotStance.Sprinting:
                    flags |= PlayerSnapshotFlags.Sprinting;
                    break;
                case PlayerSnapshotStance.Crouching:
                    flags |= PlayerSnapshotFlags.Crouching;
                    break;
                case PlayerSnapshotStance.Airborne:
                    flags |= PlayerSnapshotFlags.Airborne;
                    break;
            }

            state = new CoopRemotePlayerHostState(
                (byte)slot,
                rec.AuthoritativeState.Position,
                rec.AuthoritativeState.YawDeg,
                rec.AuthoritativeState.PitchDeg,
                stance,
                rec.LastWeaponIndex,
                rec.LastClientOverclockTier,
                flags,
                rec.LastProcessedInputTick,
                rec.AuthoritativeState.IsGrounded,
                rec.AuthoritativeState.IsSprinting);
            return true;
        }

        public uint GetLastProcessedInputTick(int slot)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers || !_slots[slot - 1].IsRegistered)
                return 0u;
            return _slots[slot - 1].LastProcessedInputTick;
        }

        public long GetInputsProcessedCount(int slot)
        {
            return (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers && _slots[slot - 1].IsRegistered)
                ? _slots[slot - 1].InputsProcessedCount
                : 0L;
        }

        public long GetDuplicateOrStaleFramesRejected(int slot)
        {
            return (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers && _slots[slot - 1].IsRegistered)
                ? _slots[slot - 1].DuplicateOrStaleFramesRejected
                : 0L;
        }

        public long GetSpeedViolationCount(int slot)
        {
            return (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers && _slots[slot - 1].IsRegistered)
                ? _slots[slot - 1].SpeedViolationCount
                : 0L;
        }

        public long GetSpoofedSlotRejectedCount(int slot)
        {
            return (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers && _slots[slot - 1].IsRegistered)
                ? _slots[slot - 1].SpoofedSlotRejectedCount
                : 0L;
        }

        public void ResetAll()
        {
            Array.Clear(_slots, 0, _slots.Length);
        }
    }

    /// <summary>
    /// Exponential 0.08s visual camera root smoothing solver decoupled from the physics root (S022 WP-05).
    /// </summary>
    public sealed class CoopVisualSmoothingOffset
    {
        public float SmoothingDurationSeconds { get; private set; }
        public Vec3 CurrentWorldOffset { get; private set; }
        public bool IsSmoothingActive => CurrentWorldOffset.LengthSq > 0f;

        public CoopVisualSmoothingOffset(float smoothingDurationSeconds = CoopPredictionConstants.VisualSmoothingDurationSeconds)
        {
            Configure(smoothingDurationSeconds);
        }

        public void Configure(float smoothingDurationSeconds)
        {
            SmoothingDurationSeconds = (float.IsNaN(smoothingDurationSeconds) || float.IsInfinity(smoothingDurationSeconds) || smoothingDurationSeconds <= 0.005f)
                ? CoopPredictionConstants.VisualSmoothingDurationSeconds
                : smoothingDurationSeconds;
        }

        public void AccumulateOffset(in Vec3 worldDelta)
        {
            if (float.IsNaN(worldDelta.X) || float.IsNaN(worldDelta.Y) || float.IsNaN(worldDelta.Z) ||
                float.IsInfinity(worldDelta.X) || float.IsInfinity(worldDelta.Y) || float.IsInfinity(worldDelta.Z))
            {
                return;
            }

            Vec3 combined = CurrentWorldOffset + worldDelta;
            float mag = combined.Length;
            if (mag > CoopPredictionConstants.HardSnapThresholdMeters && mag > 1e-6f)
            {
                float scale = CoopPredictionConstants.HardSnapThresholdMeters / mag;
                combined = combined * scale;
            }

            CurrentWorldOffset = combined;
        }

        public Vec3 Step(float deltaSeconds)
        {
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f)
                return CurrentWorldOffset;

            if (!IsSmoothingActive)
                return CurrentWorldOffset;

            // tau = duration / 3 => exp(-3) ~= 0.0498 -> >=95% decayed by duration (0.08s).
            float tau = SmoothingDurationSeconds / 3.0f;
            float decay = (float)Math.Exp(-deltaSeconds / tau);
            Vec3 next = CurrentWorldOffset * decay;

            if (next.Length <= CoopPredictionConstants.VisualSmoothingSnapEpsilonMeters)
                next = default;

            CurrentWorldOffset = next;
            return next;
        }

        public void Reset()
        {
            CurrentWorldOffset = default;
        }
    }

    public enum CoopReconciliationAction : byte
    {
        None = 0,
        IgnoredWithinDeadzone = 1,
        ReplayAndSmooth = 2,
        HardSnap = 3
    }

    public readonly struct CoopReconciliationResult
    {
        public CoopReconciliationAction Action { get; }
        public uint AckTick { get; }
        public float PositionErrorMeters { get; }
        public int ReplayedTickCount { get; }
        public Vec3 PreReconcilePosition { get; }
        public Vec3 PostReconcilePosition { get; }
        public Vec3 AddedVisualOffset { get; }

        public CoopReconciliationResult(
            CoopReconciliationAction action,
            uint ackTick,
            float positionErrorMeters,
            int replayedTickCount,
            Vec3 preReconcilePosition,
            Vec3 postReconcilePosition,
            Vec3 addedVisualOffset)
        {
            Action = action;
            AckTick = ackTick;
            PositionErrorMeters = positionErrorMeters;
            ReplayedTickCount = replayedTickCount;
            PreReconcilePosition = preReconcilePosition;
            PostReconcilePosition = postReconcilePosition;
            AddedVisualOffset = addedVisualOffset;
        }
    }

    public delegate CoopPredictedState ClientPredictionReplayStepper(
        in CoopPredictedState previous,
        in CoopMovementInputFrame input,
        in CoopMovementTuning tuning);

    /// <summary>
    /// Pure C# Client-Side Prediction (CSP) &amp; Reconciliation coordinator (S022 WP-01..WP-05).
    /// Zero UnityEngine references, zero steady-state allocations.
    /// </summary>
    public sealed class CoopClientPredictionEngine
    {
        private readonly CoopMovementInputFrame[] _replayScratch =
            new CoopMovementInputFrame[CoopPredictionConstants.RingBufferCapacity];
        private readonly CoopMovementInputFrame[] _packetFrameScratch =
            new CoopMovementInputFrame[CoopMovementInputPacketCodec.MaxFramesPerPacket];

        public CoopPredictionRingBuffer History { get; } = new CoopPredictionRingBuffer();
        public CoopVisualSmoothingOffset VisualSmoothing { get; } = new CoopVisualSmoothingOffset();
        public CoopMovementTuning Tuning { get; set; }

        public CoopPredictedState CurrentState { get; private set; }
        public bool HasReconciled { get; private set; }
        public uint LastReconciledAckTick { get; private set; }
        public long TotalPredictions { get; private set; }
        public long TotalReconciliations { get; private set; }
        public long IgnoredCount { get; private set; }
        public long SmoothReplayCount { get; private set; }
        public long HardSnapCount { get; private set; }
        public long StaleAckRejectedCount { get; private set; }
        public float LastObservedErrorMeters { get; private set; }
        public float MaxObservedErrorMeters { get; private set; }

        public CoopClientPredictionEngine()
            : this(CoopMovementTuning.Default)
        {
        }

        public CoopClientPredictionEngine(CoopMovementTuning tuning)
        {
            Tuning = tuning;
            CurrentState = CoopPredictedState.CreateInitial(default);
        }

        public void Reset(in Vec3 spawnPosition, float yawDeg = 0f, float pitchDeg = 0f, bool isGrounded = true)
        {
            History.Clear();
            VisualSmoothing.Reset();
            CurrentState = CoopPredictedState.CreateInitial(in spawnPosition, yawDeg, pitchDeg, isGrounded);
            HasReconciled = false;
            LastReconciledAckTick = 0u;
            TotalPredictions = 0L;
            TotalReconciliations = 0L;
            IgnoredCount = 0L;
            SmoothReplayCount = 0L;
            HardSnapCount = 0L;
            StaleAckRejectedCount = 0L;
            LastObservedErrorMeters = 0f;
            MaxObservedErrorMeters = 0f;
        }

        public void SetInitialState(in CoopPredictedState state)
        {
            History.Clear();
            VisualSmoothing.Reset();
            CurrentState = state;
        }

        /// <summary>
        /// Applies an unacknowledged authoritative spawn or teleport position without mutating
        /// <see cref="LastReconciledAckTick"/> so subsequent client input ack ticks are never poisoned.
        /// </summary>
        public void SyncAuthoritativeSpawnOrTeleport(in Vec3 authPos)
        {
            History.Clear();
            VisualSmoothing.Reset();
            CurrentState = CurrentState.WithAuthoritativePosition(
                CurrentState.Tick,
                in authPos,
                default,
                CurrentState.IsGrounded,
                overrideVelAndGrounded: false);
        }

        public void ForceCurrentStateAndRecord(in CoopMovementInputFrame rawInput, in CoopPredictedState observedState)
        {
            CoopMovementInputFrame quantized = CoopMovementInputPacketCodec.QuantizeFrame(in rawInput);
            CurrentState = observedState;
            History.Record(in quantized, in observedState);
            TotalPredictions++;
        }

        public CoopPredictedState RecordAndPredict(
            in CoopMovementInputFrame rawInput,
            in Vec3 externalKnockback = default,
            float floorHeightY = 0f,
            bool enforceFloorClamp = true)
        {
            CoopMovementInputFrame quantized = CoopMovementInputPacketCodec.QuantizeFrame(in rawInput);
            CoopPredictedState next = CoopPlayerKinematicSimulator.Step(
                CurrentState,
                in quantized,
                Tuning,
                in externalKnockback,
                floorHeightY,
                enforceFloorClamp);
            CurrentState = next;
            History.Record(in quantized, in next);
            TotalPredictions++;
            return next;
        }

        public bool TryBuildRedundantInputPacket(
            byte playerSlot,
            Span<byte> destination,
            out int bytesWritten)
        {
            int count = History.CollectRecentInputs(_packetFrameScratch, CoopPredictionConstants.RedundantInputFrames);
            if (count <= 0)
            {
                bytesWritten = 0;
                return false;
            }

            return CoopMovementInputPacketCodec.TryEncodePacket(
                playerSlot,
                new ReadOnlySpan<CoopMovementInputFrame>(_packetFrameScratch, 0, count),
                destination,
                out bytesWritten);
        }

        public CoopReconciliationResult ReconcileWithHost(
            uint ackTick,
            in Vec3 authPos,
            in Vec3 authVel = default,
            bool authGrounded = true,
            bool hasAuthVelAndGrounded = false,
            ClientPredictionReplayStepper customReplayStepper = null,
            float floorHeightY = 0f,
            bool enforceFloorClamp = true)
        {
            if (ackTick == 0u)
                return new CoopReconciliationResult(CoopReconciliationAction.None, 0u, 0f, 0, CurrentState.Position, CurrentState.Position, default);

            if (HasReconciled && ackTick <= LastReconciledAckTick)
            {
                StaleAckRejectedCount++;
                return new CoopReconciliationResult(CoopReconciliationAction.None, ackTick, 0f, 0, CurrentState.Position, CurrentState.Position, default);
            }

            Vec3 preReconcilePos = CurrentState.Position;
            bool hadTickInHistory = History.TryGetState(ackTick, out CoopPredictedState predictedAtAck);
            Vec3 comparedPredictedPos = hadTickInHistory ? predictedAtAck.Position : preReconcilePos;

            float errorMeters = (comparedPredictedPos - authPos).Length;
            LastObservedErrorMeters = errorMeters;
            if (errorMeters > MaxObservedErrorMeters)
                MaxObservedErrorMeters = errorMeters;

            HasReconciled = true;
            LastReconciledAckTick = ackTick;
            TotalReconciliations++;

            if (errorMeters < CoopPredictionConstants.IgnoreThresholdMeters)
            {
                IgnoredCount++;
                History.PruneBefore(ackTick);
                return new CoopReconciliationResult(
                    CoopReconciliationAction.IgnoredWithinDeadzone,
                    ackTick,
                    errorMeters,
                    0,
                    preReconcilePos,
                    preReconcilePos,
                    default);
            }

            if (errorMeters > CoopPredictionConstants.HardSnapThresholdMeters || (!hadTickInHistory && History.Count == 0))
            {
                HardSnapCount++;
                VisualSmoothing.Reset();
                History.Clear();
                CurrentState = new CoopPredictedState(
                    ackTick,
                    authPos,
                    hasAuthVelAndGrounded ? authVel : default,
                    CurrentState.YawDeg,
                    CurrentState.PitchDeg,
                    hasAuthVelAndGrounded ? authGrounded : CurrentState.IsGrounded,
                    false,
                    CurrentState.Stamina,
                    CurrentState.StaminaExhausted,
                    CurrentState.StaminaRegenDelay);

                return new CoopReconciliationResult(
                    CoopReconciliationAction.HardSnap,
                    ackTick,
                    errorMeters,
                    0,
                    preReconcilePos,
                    CurrentState.Position,
                    default);
            }

            // Smooth replay zone [0.08m .. 2.50m]
            SmoothReplayCount++;
            CoopPredictedState baseState = hadTickInHistory
                ? predictedAtAck.WithAuthoritativePosition(ackTick, in authPos, in authVel, authGrounded, hasAuthVelAndGrounded)
                : CurrentState.WithAuthoritativePosition(ackTick, in authPos, in authVel, authGrounded, hasAuthVelAndGrounded);

            if (hadTickInHistory)
                History.TryUpdateState(ackTick, in baseState);

            int replayCount = History.CollectUnacknowledgedInputs(ackTick, _replayScratch);
            CoopPredictedState replayed = baseState;
            for (int i = 0; i < replayCount; i++)
            {
                CoopMovementInputFrame frame = _replayScratch[i];
                replayed = customReplayStepper != null
                    ? customReplayStepper(in replayed, in frame, Tuning)
                    : CoopPlayerKinematicSimulator.Step(in replayed, in frame, Tuning, default, floorHeightY, enforceFloorClamp);
                History.TryUpdateState(frame.Tick, in replayed);
            }

            CurrentState = replayed;
            History.PruneBefore(ackTick);

            Vec3 addedOffset = preReconcilePos - CurrentState.Position;
            VisualSmoothing.AccumulateOffset(in addedOffset);

            return new CoopReconciliationResult(
                CoopReconciliationAction.ReplayAndSmooth,
                ackTick,
                errorMeters,
                replayCount,
                preReconcilePos,
                CurrentState.Position,
                addedOffset);
        }
    }
}
