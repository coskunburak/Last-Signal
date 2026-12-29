using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    [Flags]
    public enum PlayerAnimFlags : ushort
    {
        None        = 0,
        Sprinting   = 1 << 0,
        Crouching   = 1 << 1,
        Grounded    = 1 << 2,
        Ads         = 1 << 3,
        Downed      = 1 << 4,
        Reviving    = 1 << 5,
        Reloading   = 1 << 6,
        Prone       = 1 << 7,
        Sliding     = 1 << 8,
        Dead        = 1 << 9,
        Bleeding    = 1 << 10,
        Rolling     = 1 << 11,
        RelaxedIdle = 1 << 12,
        TurnLeft    = 1 << 13,
        TurnRight   = 1 << 14
    }

    /// <summary>
    /// Quantized, compact (9-byte wire footprint &lt;= 16 bytes) 3P character animation state
    /// for 1-4P co-op synchronization without UnityEngine or NGO references.
    /// </summary>
    public struct PlayerAnimNetState : IEquatable<PlayerAnimNetState>
    {
        public const int WireSizeBytes = 9; // 1 + 1 + 2 + 1 + 1 + 1 + 2 = 9 bytes
        public const byte ActionNone = 0;
        public const byte ActionFire = 1;
        public const byte ActionReload = 2;
        public const byte ActionMelee = 3;
        public const byte ActionThrowGrenade = 4;
        public const byte ActionRoll = 5;
        public const byte ActionJump = 6;
        public const byte ActionHitReact = 7;
        public const byte ActionDeath = 8;
        public const byte ActionRevive = 9;
        public const byte ActionEquip = 10;
        public const byte ActionMisc = 11;
        public const byte ActionSocial = 12;
        public const byte ActionIdleBreak = 13;

        public sbyte MoveXQuantized;     // [-100..100] -> [-1.0..1.0]
        public sbyte MoveYQuantized;     // [-100..100] -> [-1.0..1.0]
        public short AimPitchCentideg;   // [-9000..9000] -> [-90.0..90.0 deg]
        public byte WeaponSlot;
        public byte ActionCounter;       // Monotonic counter for discrete Fire/Reload/Melee triggers
        public byte LastActionType;      // 0=None, 1=Fire, 2=Reload, 3=Melee
        public ushort Flags;             // PlayerAnimFlags

        public bool HasFlag(PlayerAnimFlags flag)
        {
            return (Flags & (ushort)flag) != 0;
        }

        public static sbyte QuantizeAxis(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return 0;

            float clamped = value < -1f ? -1f : (value > 1f ? 1f : value);
            int rounded = (int)Math.Round(clamped * 100f, MidpointRounding.AwayFromZero);
            if (rounded < -100) rounded = -100;
            if (rounded > 100) rounded = 100;
            return (sbyte)rounded;
        }

        public static float DequantizeAxis(sbyte quantized)
        {
            int clamped = quantized < -100 ? -100 : (quantized > 100 ? 100 : quantized);
            return clamped * 0.01f;
        }

        public static short QuantizePitch(float degrees)
        {
            if (float.IsNaN(degrees) || float.IsInfinity(degrees))
                return 0;

            float clamped = degrees < -90f ? -90f : (degrees > 90f ? 90f : degrees);
            int rounded = (int)Math.Round(clamped * 100f, MidpointRounding.AwayFromZero);
            if (rounded < -9000) rounded = -9000;
            if (rounded > 9000) rounded = 9000;
            return (short)rounded;
        }

        public static float DequantizePitch(short centideg)
        {
            int clamped = centideg < -9000 ? -9000 : (centideg > 9000 ? 9000 : centideg);
            return clamped * 0.01f;
        }

        public static byte AdvanceActionCounter(byte current)
        {
            return unchecked((byte)(current + 1));
        }

        /// <summary>
        /// Wraparound-safe comparison using signed byte modular difference (handles 255 -> 0).
        /// </summary>
        public static bool IsActionCounterNewer(byte incoming, byte lastProcessed)
        {
            return unchecked((sbyte)(incoming - lastProcessed)) > 0;
        }

        public static byte ComputeActionDelta(byte incoming, byte lastProcessed)
        {
            int diff = unchecked((sbyte)(incoming - lastProcessed));
            return diff > 0 ? (byte)diff : (byte)0;
        }

        public bool Equals(PlayerAnimNetState other)
        {
            return MoveXQuantized == other.MoveXQuantized
                && MoveYQuantized == other.MoveYQuantized
                && AimPitchCentideg == other.AimPitchCentideg
                && WeaponSlot == other.WeaponSlot
                && ActionCounter == other.ActionCounter
                && LastActionType == other.LastActionType
                && Flags == other.Flags;
        }

        public override bool Equals(object obj)
        {
            return obj is PlayerAnimNetState other && Equals(other);
        }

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

        public static bool operator ==(PlayerAnimNetState left, PlayerAnimNetState right) => left.Equals(right);
        public static bool operator !=(PlayerAnimNetState left, PlayerAnimNetState right) => !left.Equals(right);

        public override string ToString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "AnimState(mx={0},my={1},pitch={2},slot={3},act={4}/{5},flags=0x{6:X4})",
                MoveXQuantized,
                MoveYQuantized,
                AimPitchCentideg,
                WeaponSlot,
                ActionCounter,
                LastActionType,
                Flags);
        }
    }
}
