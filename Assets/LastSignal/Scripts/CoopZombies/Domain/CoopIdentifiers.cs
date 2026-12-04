using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Persistent Steam account identity (REQ-DAT-001). Never reused as a transient match entity ID.
    /// </summary>
    public readonly struct SteamAccountId : IEquatable<SteamAccountId>
    {
        public ulong Value { get; }
        public bool IsValid => Value != 0UL;

        public SteamAccountId(ulong value)
        {
            if (value == 0UL)
                throw new ArgumentOutOfRangeException(nameof(value), "SteamAccountId must be non-zero.");
            Value = value;
        }

        public bool Equals(SteamAccountId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is SteamAccountId other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public override string ToString() => Value.ToString();
        public static bool operator ==(SteamAccountId left, SteamAccountId right) => left.Equals(right);
        public static bool operator !=(SteamAccountId left, SteamAccountId right) => !left.Equals(right);
    }

    /// <summary>
    /// Transient 1..4 player slot inside a single Co-op match session.
    /// </summary>
    public readonly struct MatchPlayerId : IEquatable<MatchPlayerId>
    {
        public int Slot { get; }
        public bool IsValid => Slot >= 1 && Slot <= 4;

        public MatchPlayerId(int slot)
        {
            if (slot < 1 || slot > 4)
                throw new ArgumentOutOfRangeException(nameof(slot), "MatchPlayerId slot must be in 1..4.");
            Slot = slot;
        }

        public bool Equals(MatchPlayerId other) => Slot == other.Slot;
        public override bool Equals(object obj) => obj is MatchPlayerId other && Equals(other);
        public override int GetHashCode() => Slot.GetHashCode();
        public override string ToString() => "P" + Slot;
        public static bool operator ==(MatchPlayerId left, MatchPlayerId right) => left.Equals(right);
        public static bool operator !=(MatchPlayerId left, MatchPlayerId right) => !left.Equals(right);
    }

    /// <summary>
    /// Idempotency token for client-to-host RPC commands (client slot + monotonic sequence).
    /// </summary>
    public readonly struct CommandId : IEquatable<CommandId>
    {
        public int PlayerSlot { get; }
        public long Sequence { get; }

        public CommandId(int playerSlot, long sequence)
        {
            if (playerSlot < 0 || playerSlot > 4)
                throw new ArgumentOutOfRangeException(nameof(playerSlot), "PlayerSlot must be 0 (Host) or 1..4.");
            if (sequence <= 0)
                throw new ArgumentOutOfRangeException(nameof(sequence), "Command sequence must be positive.");
            PlayerSlot = playerSlot;
            Sequence = sequence;
        }

        public bool Equals(CommandId other) => PlayerSlot == other.PlayerSlot && Sequence == other.Sequence;
        public override bool Equals(object obj) => obj is CommandId other && Equals(other);
        public override int GetHashCode() => unchecked((PlayerSlot * 397) ^ Sequence.GetHashCode());
        public override string ToString() => $"Cmd({PlayerSlot}:{Sequence})";
        public static bool operator ==(CommandId left, CommandId right) => left.Equals(right);
        public static bool operator !=(CommandId left, CommandId right) => !left.Equals(right);
    }

    public readonly struct ZoneId : IEquatable<ZoneId>
    {
        public string Value { get; }

        public ZoneId(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("ZoneId cannot be null or whitespace.", nameof(value));
            Value = value.Trim();
        }

        public bool Equals(ZoneId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is ZoneId other && Equals(other);
        public override int GetHashCode() => Value != null ? StringComparer.Ordinal.GetHashCode(Value) : 0;
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(ZoneId left, ZoneId right) => left.Equals(right);
        public static bool operator !=(ZoneId left, ZoneId right) => !left.Equals(right);
    }

    public readonly struct SocketId : IEquatable<SocketId>
    {
        public string Value { get; }

        public SocketId(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("SocketId cannot be null or whitespace.", nameof(value));
            Value = value.Trim();
        }

        public bool Equals(SocketId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is SocketId other && Equals(other);
        public override int GetHashCode() => Value != null ? StringComparer.Ordinal.GetHashCode(Value) : 0;
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(SocketId left, SocketId right) => left.Equals(right);
        public static bool operator !=(SocketId left, SocketId right) => !left.Equals(right);
    }

    public readonly struct WeaponId : IEquatable<WeaponId>
    {
        public string Value { get; }

        public WeaponId(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException("WeaponId cannot be null or whitespace.", nameof(value));
            Value = value.Trim();
        }

        public bool Equals(WeaponId other) => string.Equals(Value, other.Value, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is WeaponId other && Equals(other);
        public override int GetHashCode() => Value != null ? StringComparer.Ordinal.GetHashCode(Value) : 0;
        public override string ToString() => Value ?? string.Empty;
        public static bool operator ==(WeaponId left, WeaponId right) => left.Equals(right);
        public static bool operator !=(WeaponId left, WeaponId right) => !left.Equals(right);
    }

    /// <summary>
    /// 64-character lowercase SHA-256 hex digest for host/client catalog handshake (REQ-DAT-002).
    /// </summary>
    public readonly struct CatalogChecksum : IEquatable<CatalogChecksum>
    {
        public string Hex { get; }

        public CatalogChecksum(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex) || hex.Length != 64)
                throw new ArgumentException("CatalogChecksum must be a 64-char SHA-256 hex string.", nameof(hex));
            Hex = hex.ToLowerInvariant();
        }

        public bool Equals(CatalogChecksum other) => string.Equals(Hex, other.Hex, StringComparison.Ordinal);
        public override bool Equals(object obj) => obj is CatalogChecksum other && Equals(other);
        public override int GetHashCode() => Hex != null ? StringComparer.Ordinal.GetHashCode(Hex) : 0;
        public override string ToString() => Hex ?? string.Empty;
        public static bool operator ==(CatalogChecksum left, CatalogChecksum right) => left.Equals(right);
        public static bool operator !=(CatalogChecksum left, CatalogChecksum right) => !left.Equals(right);
    }
}
