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
        public bool IsValid => PlayerSlot >= 0 && PlayerSlot <= 4 && Sequence > 0L;

        public CommandId(int playerSlot, long sequence)
        {
            if (playerSlot < 0 || playerSlot > 4)
                throw new ArgumentOutOfRangeException(nameof(playerSlot), "PlayerSlot must be 0 (Host) or 1..4.");
            if (sequence <= 0)
                throw new ArgumentOutOfRangeException(nameof(sequence), "Command sequence must be positive.");
            PlayerSlot = playerSlot;
            Sequence = sequence;
        }

        public static bool TryCreate(int playerSlot, long sequence, out CommandId commandId)
        {
            if (playerSlot < 0 || playerSlot > 4 || sequence <= 0L)
            {
                commandId = default;
                return false;
            }

            commandId = new CommandId(playerSlot, sequence);
            return true;
        }

        public bool Equals(CommandId other) => PlayerSlot == other.PlayerSlot && Sequence == other.Sequence;
        public override bool Equals(object obj) => obj is CommandId other && Equals(other);
        public override int GetHashCode() => unchecked((PlayerSlot * 397) ^ Sequence.GetHashCode());
        public override string ToString() => $"Cmd({PlayerSlot}:{Sequence})";
        public static bool operator ==(CommandId left, CommandId right) => left.Equals(right);
        public static bool operator !=(CommandId left, CommandId right) => !left.Equals(right);
    }

    /// <summary>
    /// Pure C# monotonic per-PlayerSlot CommandId generator (S026 WP-01).
    /// Slot 0 is reserved for Host-authoritative system awards; Slots 1..4 belong to players P1..P4.
    /// Zero heap allocations after construction.
    /// </summary>
    public sealed class CoopCommandIdGenerator
    {
        public const int MinPlayerSlot = 0;
        public const int MaxPlayerSlot = 4;
        private const int SlotCount = MaxPlayerSlot + 1;

        private readonly long[] _lastSequence = new long[SlotCount];

        public int DefaultPlayerSlot { get; private set; }

        public CoopCommandIdGenerator(int defaultPlayerSlot = 1, long initialSequence = 0L)
        {
            if (defaultPlayerSlot < MinPlayerSlot || defaultPlayerSlot > MaxPlayerSlot)
                throw new ArgumentOutOfRangeException(nameof(defaultPlayerSlot), "PlayerSlot must be in 0..4.");
            if (initialSequence < 0L)
                throw new ArgumentOutOfRangeException(nameof(initialSequence), "Initial sequence cannot be negative.");

            DefaultPlayerSlot = defaultPlayerSlot;
            _lastSequence[defaultPlayerSlot] = initialSequence;
        }

        public void SetDefaultPlayerSlot(int playerSlot)
        {
            if (playerSlot < MinPlayerSlot || playerSlot > MaxPlayerSlot)
                throw new ArgumentOutOfRangeException(nameof(playerSlot), "PlayerSlot must be in 0..4.");
            DefaultPlayerSlot = playerSlot;
        }

        public CommandId Next()
        {
            return NextForSlot(DefaultPlayerSlot);
        }

        public CommandId NextForSlot(int playerSlot)
        {
            if (playerSlot < MinPlayerSlot || playerSlot > MaxPlayerSlot)
                throw new ArgumentOutOfRangeException(nameof(playerSlot), "PlayerSlot must be in 0..4.");
            if (_lastSequence[playerSlot] == long.MaxValue)
                throw new InvalidOperationException($"Command sequence exhausted for slot {playerSlot}.");

            long next = _lastSequence[playerSlot] + 1L;
            _lastSequence[playerSlot] = next;
            return new CommandId(playerSlot, next);
        }

        public long PeekLastSequence(int playerSlot)
        {
            if (playerSlot < MinPlayerSlot || playerSlot > MaxPlayerSlot)
                return 0L;
            return _lastSequence[playerSlot];
        }

        public void AdvanceMinimumSequence(int playerSlot, long minimumSequence)
        {
            if (playerSlot < MinPlayerSlot || playerSlot > MaxPlayerSlot)
                return;
            if (minimumSequence > _lastSequence[playerSlot])
                _lastSequence[playerSlot] = minimumSequence;
        }

        public void ResetSlot(int playerSlot)
        {
            if (playerSlot < MinPlayerSlot || playerSlot > MaxPlayerSlot)
                return;
            _lastSequence[playerSlot] = 0L;
        }

        public void ResetAll()
        {
            Array.Clear(_lastSequence, 0, _lastSequence.Length);
        }
    }

    /// <summary>
    /// Deterministic, locale-invariant 32-bit target identifier hash for zone doors, barricade sockets,
    /// and station IDs transmitted over compact economy RPCs (S026).
    /// </summary>
    public static class CoopEconomyTargetId
    {
        private const uint FnvOffsetBasis = 2166136261u;
        private const uint FnvPrime = 16777619u;

        public static int FromKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                return 0;

            string trimmed = key.Trim();
            uint hash = FnvOffsetBasis;
            for (int i = 0; i < trimmed.Length; i++)
            {
                char ch = trimmed[i];
                hash ^= (byte)(ch & 0xFF);
                hash *= FnvPrime;
                hash ^= (byte)((ch >> 8) & 0xFF);
                hash *= FnvPrime;
            }

            int signed = unchecked((int)hash);
            return signed == 0 ? 1 : signed;
        }

        public static int FromZoneId(ZoneId zoneId) => FromKey(zoneId.Value);
        public static int FromSocketId(SocketId socketId) => FromKey(socketId.Value);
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
