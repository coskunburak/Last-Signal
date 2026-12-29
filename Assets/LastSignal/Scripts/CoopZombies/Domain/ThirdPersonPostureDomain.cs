using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Compact 1-byte bitfield encoding third-person tactical posture flags.
    /// </summary>
    [Flags]
    public enum ThirdPersonStanceFlags : byte
    {
        None = 0,
        Crouching = 1 << 0,
        Sprinting = 1 << 1,
        AimingAds = 1 << 2,
        Reloading = 1 << 3,
        Downed = 1 << 4,
        Prone = 1 << 5,
        Sliding = 1 << 6,
        Airborne = 1 << 7
    }

    /// <summary>
    /// Immutable third-person posture output produced by <see cref="ThirdPersonPostureState.Step"/>
    /// or <see cref="ThirdPersonPostureCodec.UnpackToSnapshot"/>.
    /// </summary>
    public readonly struct ThirdPersonPostureSnapshot
    {
        public readonly float SmoothedMoveX;      // [-1..1]
        public readonly float SmoothedMoveY;      // [-1..1]
        public readonly float CrouchWeight;       // [0..1]
        public readonly float SpinePitchDeg;      // 30% of clamped aim pitch
        public readonly float UpperChestPitchDeg; // 40% of clamped aim pitch
        public readonly float HeadPitchDeg;       // 30% of clamped aim pitch
        public readonly float LeftHandIkWeight;   // 1.0 when holding weapon, 0.0 during reload/downed
        public readonly ThirdPersonStanceFlags Flags;

        public float TotalAimPitchDeg => SpinePitchDeg + UpperChestPitchDeg + HeadPitchDeg;

        public ThirdPersonPostureSnapshot(
            float smoothedMoveX,
            float smoothedMoveY,
            float crouchWeight,
            float spinePitchDeg,
            float upperChestPitchDeg,
            float headPitchDeg,
            float leftHandIkWeight,
            ThirdPersonStanceFlags flags)
        {
            SmoothedMoveX = smoothedMoveX;
            SmoothedMoveY = smoothedMoveY;
            CrouchWeight = crouchWeight;
            SpinePitchDeg = spinePitchDeg;
            UpperChestPitchDeg = upperChestPitchDeg;
            HeadPitchDeg = headPitchDeg;
            LeftHandIkWeight = leftHandIkWeight;
            Flags = flags;
        }
    }

    /// <summary>
    /// Fixed 4-byte quantized third-person posture payload for NGO 2.x replication.
    /// </summary>
    public readonly struct QuantizedThirdPersonPosture : IEquatable<QuantizedThirdPersonPosture>
    {
        public const int WireSizeBytes = 4;

        public readonly sbyte MoveXQuant;
        public readonly sbyte MoveYQuant;
        public readonly sbyte AimPitchQuant;
        public readonly byte StanceFlags;

        public ThirdPersonStanceFlags Flags => (ThirdPersonStanceFlags)StanceFlags;

        public QuantizedThirdPersonPosture(
            sbyte moveXQuant,
            sbyte moveYQuant,
            sbyte aimPitchQuant,
            byte stanceFlags)
        {
            MoveXQuant = moveXQuant;
            MoveYQuant = moveYQuant;
            AimPitchQuant = aimPitchQuant;
            StanceFlags = stanceFlags;
        }

        public bool Equals(QuantizedThirdPersonPosture other)
        {
            return MoveXQuant == other.MoveXQuant
                && MoveYQuant == other.MoveYQuant
                && AimPitchQuant == other.AimPitchQuant
                && StanceFlags == other.StanceFlags;
        }

        public override bool Equals(object obj)
        {
            return obj is QuantizedThirdPersonPosture other && Equals(other);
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

        public static bool operator ==(QuantizedThirdPersonPosture left, QuantizedThirdPersonPosture right) => left.Equals(right);
        public static bool operator !=(QuantizedThirdPersonPosture left, QuantizedThirdPersonPosture right) => !left.Equals(right);

        public string ToDebugString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "PostureQ(mx={0}, my={1}, pitch={2}, flags=0x{3:X2})",
                MoveXQuant,
                MoveYQuant,
                AimPitchQuant,
                StanceFlags);
        }
    }

    /// <summary>
    /// Deterministic pure C# third-person posture state machine:
    /// 8-way planar locomotion smoothing, crouch blending, 30%/40%/30% aim pitch distribution,
    /// and left-hand support IK reload/downed suppression.
    /// </summary>
    public struct ThirdPersonPostureState
    {
        public const float MaxDeltaTimeSeconds = 0.05f;
        public const float MaxAimPitchDegrees = 65f;
        public const float SpinePitchRatio = 0.30f;
        public const float UpperChestPitchRatio = 0.40f;
        public const float HeadPitchRatio = 0.30f;
        public const float LocomotionSmoothingRate = 12.0f;
        public const float CrouchBlendRate = 10.0f;
        public const float LeftHandIkBlendRate = 14.0f;

        public float SmoothedMoveX;
        public float SmoothedMoveY;
        public float CrouchWeight;
        public float LeftHandIkWeight;
        private bool _initialized;

        public void Reset()
        {
            SmoothedMoveX = 0f;
            SmoothedMoveY = 0f;
            CrouchWeight = 0f;
            LeftHandIkWeight = 1f;
            _initialized = true;
        }

        public ThirdPersonPostureSnapshot Step(
            Float3 worldVelocityXZ,
            Float3 forwardUnit,
            Float3 rightUnit,
            float maxSprintSpeed,
            float aimPitchDeg,
            ThirdPersonStanceFlags flags,
            float dt)
        {
            if (!_initialized)
            {
                LeftHandIkWeight = 1f;
                _initialized = true;
            }

            SmoothedMoveX = ClampScalar(SanitizeFinite(SmoothedMoveX, 0f), -1f, 1f);
            SmoothedMoveY = ClampScalar(SanitizeFinite(SmoothedMoveY, 0f), -1f, 1f);
            CrouchWeight = ClampScalar(SanitizeFinite(CrouchWeight, 0f), 0f, 1f);
            LeftHandIkWeight = ClampScalar(SanitizeFinite(LeftHandIkWeight, 1f), 0f, 1f);

            Float3 vel = worldVelocityXZ.Sanitized();
            Float3 fwd = forwardUnit.Sanitized();
            Float3 right = rightUnit.Sanitized();

            float clampedDt = IsFinite(dt) && dt > 0f ? MathF.Min(dt, MaxDeltaTimeSeconds) : 0f;
            float safeMaxSpeed = IsFinite(maxSprintSpeed) && maxSprintSpeed > 0.001f ? maxSprintSpeed : 1f;

            float rawFwd = ClampScalar((vel.X * fwd.X + vel.Z * fwd.Z) / safeMaxSpeed, -1f, 1f);
            float rawRight = ClampScalar((vel.X * right.X + vel.Z * right.Z) / safeMaxSpeed, -1f, 1f);

            float alphaLoco = clampedDt > 0f ? 1f - MathF.Exp(-LocomotionSmoothingRate * clampedDt) : 0f;
            SmoothedMoveX = ClampScalar(SmoothedMoveX + (rawRight - SmoothedMoveX) * alphaLoco, -1f, 1f);
            SmoothedMoveY = ClampScalar(SmoothedMoveY + (rawFwd - SmoothedMoveY) * alphaLoco, -1f, 1f);

            float targetCrouch = (flags & ThirdPersonStanceFlags.Crouching) != 0 ? 1f : 0f;
            float alphaCrouch = clampedDt > 0f ? 1f - MathF.Exp(-CrouchBlendRate * clampedDt) : 0f;
            CrouchWeight = ClampScalar(CrouchWeight + (targetCrouch - CrouchWeight) * alphaCrouch, 0f, 1f);

            float clampedPitch = (flags & (ThirdPersonStanceFlags.Downed | ThirdPersonStanceFlags.Prone)) != 0
                ? ((flags & ThirdPersonStanceFlags.Prone) != 0 && (flags & ThirdPersonStanceFlags.Downed) == 0
                    ? ClampScalar(SanitizeFinite(aimPitchDeg, 0f), -PronePostureDomain.ProneMaxPitchDegrees, PronePostureDomain.ProneMaxPitchDegrees)
                    : 0f)
                : ClampScalar(SanitizeFinite(aimPitchDeg, 0f), -MaxAimPitchDegrees, MaxAimPitchDegrees);

            float spinePitch = clampedPitch * SpinePitchRatio;
            float upperChestPitch = clampedPitch * UpperChestPitchRatio;
            float headPitch = clampedPitch * HeadPitchRatio;

            bool suppressLeftHand = (flags & (ThirdPersonStanceFlags.Reloading | ThirdPersonStanceFlags.Downed | ThirdPersonStanceFlags.Prone | ThirdPersonStanceFlags.Sliding)) != 0;
            float targetIkWeight = suppressLeftHand ? 0f : 1f;
            float alphaIk = clampedDt > 0f ? 1f - MathF.Exp(-LeftHandIkBlendRate * clampedDt) : 0f;
            LeftHandIkWeight = ClampScalar(LeftHandIkWeight + (targetIkWeight - LeftHandIkWeight) * alphaIk, 0f, 1f);

            return new ThirdPersonPostureSnapshot(
                SmoothedMoveX,
                SmoothedMoveY,
                CrouchWeight,
                spinePitch,
                upperChestPitch,
                headPitch,
                LeftHandIkWeight,
                flags);
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float SanitizeFinite(float v, float fallback) => IsFinite(v) ? v : fallback;

        private static float ClampScalar(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }

    /// <summary>
    /// Lossy-bounded 4-byte quantizer/dequantizer for third-person posture synchronization.
    /// </summary>
    public static class ThirdPersonPostureCodec
    {
        public static sbyte QuantizeAxis(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return 0;

            float clamped = ClampScalar(value, -1f, 1f);
            int q = (int)MathF.Round(clamped * 127f, MidpointRounding.AwayFromZero);
            if (q < -127) q = -127;
            if (q > 127) q = 127;
            return (sbyte)q;
        }

        public static float DequantizeAxis(sbyte quantized)
        {
            float value = quantized / 127f;
            return ClampScalar(value, -1f, 1f);
        }

        public static sbyte QuantizeAimPitchDeg(float pitchDeg)
        {
            if (float.IsNaN(pitchDeg) || float.IsInfinity(pitchDeg))
                return 0;

            float clamped = ClampScalar(pitchDeg, -ThirdPersonPostureState.MaxAimPitchDegrees, ThirdPersonPostureState.MaxAimPitchDegrees);
            int q = (int)MathF.Round(clamped, MidpointRounding.AwayFromZero);
            int limit = (int)ThirdPersonPostureState.MaxAimPitchDegrees;
            if (q < -limit) q = -limit;
            if (q > limit) q = limit;
            return (sbyte)q;
        }

        public static float DequantizeAimPitchDeg(sbyte quantized)
        {
            return ClampScalar(quantized, -ThirdPersonPostureState.MaxAimPitchDegrees, ThirdPersonPostureState.MaxAimPitchDegrees);
        }

        public static QuantizedThirdPersonPosture Pack(
            float moveX,
            float moveY,
            float aimPitchDeg,
            ThirdPersonStanceFlags flags)
        {
            return new QuantizedThirdPersonPosture(
                QuantizeAxis(moveX),
                QuantizeAxis(moveY),
                QuantizeAimPitchDeg(aimPitchDeg),
                (byte)flags);
        }

        public static QuantizedThirdPersonPosture Pack(in ThirdPersonPostureSnapshot snapshot)
        {
            return Pack(
                snapshot.SmoothedMoveX,
                snapshot.SmoothedMoveY,
                snapshot.TotalAimPitchDeg,
                snapshot.Flags);
        }

        public static void Unpack(
            in QuantizedThirdPersonPosture packed,
            out float moveX,
            out float moveY,
            out float aimPitchDeg,
            out ThirdPersonStanceFlags flags)
        {
            moveX = DequantizeAxis(packed.MoveXQuant);
            moveY = DequantizeAxis(packed.MoveYQuant);
            aimPitchDeg = DequantizeAimPitchDeg(packed.AimPitchQuant);
            flags = packed.Flags;
        }

        public static ThirdPersonPostureSnapshot UnpackToSnapshot(in QuantizedThirdPersonPosture packed)
        {
            Unpack(in packed, out float moveX, out float moveY, out float aimPitchDeg, out ThirdPersonStanceFlags flags);

            bool isDowned = (flags & ThirdPersonStanceFlags.Downed) != 0;
            bool isProne = (flags & ThirdPersonStanceFlags.Prone) != 0;
            bool isReloading = (flags & ThirdPersonStanceFlags.Reloading) != 0;
            bool isCrouching = (flags & ThirdPersonStanceFlags.Crouching) != 0;
            bool isSliding = (flags & ThirdPersonStanceFlags.Sliding) != 0;

            float effectivePitch = isDowned ? 0f : (isProne ? ClampScalar(aimPitchDeg, -PronePostureDomain.ProneMaxPitchDegrees, PronePostureDomain.ProneMaxPitchDegrees) : aimPitchDeg);
            return new ThirdPersonPostureSnapshot(
                moveX,
                moveY,
                isCrouching ? 1f : 0f,
                effectivePitch * ThirdPersonPostureState.SpinePitchRatio,
                effectivePitch * ThirdPersonPostureState.UpperChestPitchRatio,
                effectivePitch * ThirdPersonPostureState.HeadPitchRatio,
                (isReloading || isDowned || isProne || isSliding) ? 0f : 1f,
                flags);
        }

        public static int WriteBytes(in QuantizedThirdPersonPosture packed, byte[] buffer, int offset)
        {
            if (buffer == null)
                throw new ArgumentNullException(nameof(buffer));
            if (offset < 0 || offset + QuantizedThirdPersonPosture.WireSizeBytes > buffer.Length)
                throw new ArgumentOutOfRangeException(nameof(offset));

            buffer[offset] = unchecked((byte)packed.MoveXQuant);
            buffer[offset + 1] = unchecked((byte)packed.MoveYQuant);
            buffer[offset + 2] = unchecked((byte)packed.AimPitchQuant);
            buffer[offset + 3] = packed.StanceFlags;
            return QuantizedThirdPersonPosture.WireSizeBytes;
        }

        public static QuantizedThirdPersonPosture ReadBytes(byte[] buffer, int offset)
        {
            if (buffer == null)
                throw new ArgumentNullException(nameof(buffer));
            if (offset < 0 || offset + QuantizedThirdPersonPosture.WireSizeBytes > buffer.Length)
                throw new ArgumentOutOfRangeException(nameof(offset));

            return new QuantizedThirdPersonPosture(
                unchecked((sbyte)buffer[offset]),
                unchecked((sbyte)buffer[offset + 1]),
                unchecked((sbyte)buffer[offset + 2]),
                buffer[offset + 3]);
        }

        private static float ClampScalar(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
