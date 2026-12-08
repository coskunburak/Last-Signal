using System;
using System.Globalization;
using System.Text;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Deterministic rejection reasons returned by Host connection approval (S019 / D-002 / D-003).
    /// </summary>
    public enum CoopConnectionRejectionReason : byte
    {
        None = 0,
        InvalidPayload = 1,
        ProtocolVersionMismatch = 2,
        BalanceChecksumMismatch = 3,
        MatchFull = 4,
        DuplicateClient = 5,
        LateJoinWindowClosed = 6,
        SessionNotAccepting = 7
    }

    /// <summary>
    /// Fixed-format client handshake payload transmitted in NGO ConnectionData.
    /// </summary>
    public readonly struct CoopConnectionApprovalPayload
    {
        public ushort ProtocolVersion { get; }
        public string BuildTag { get; }
        public string BalanceChecksum { get; }
        public string PlayerName { get; }

        public CoopConnectionApprovalPayload(
            ushort protocolVersion,
            string buildTag,
            string balanceChecksum,
            string playerName)
        {
            ProtocolVersion = protocolVersion;
            BuildTag = string.IsNullOrWhiteSpace(buildTag) ? string.Empty : buildTag.Trim();
            BalanceChecksum = string.IsNullOrWhiteSpace(balanceChecksum) ? string.Empty : balanceChecksum.Trim();
            PlayerName = string.IsNullOrWhiteSpace(playerName) ? "Survivor" : playerName.Trim();
        }
    }

    /// <summary>
    /// Authoritative Host connection approval evaluation outcome.
    /// </summary>
    public readonly struct CoopConnectionApprovalDecision
    {
        public bool Approved { get; }
        public int AssignedSlot { get; }
        public CoopConnectionRejectionReason Reason { get; }
        public string ReasonText { get; }

        public CoopConnectionApprovalDecision(
            bool approved,
            int assignedSlot,
            CoopConnectionRejectionReason reason,
            string reasonText)
        {
            Approved = approved;
            AssignedSlot = assignedSlot;
            Reason = reason;
            ReasonText = reasonText ?? string.Empty;
        }
    }

    /// <summary>
    /// Locale-invariant binary codec for NGO ConnectionData approval handshakes.
    /// </summary>
    public static class CoopConnectionApprovalCodec
    {
        public const byte Magic0 = (byte)'L';
        public const byte Magic1 = (byte)'S';
        public const ushort CurrentProtocolVersion = 2;
        public const string DefaultBuildTag = "LS-COOP-V2";
        public const int MaxPayloadBytes = 256;
        public const int MaxLateJoinWave = 3;
        private const int MinHeaderBytes = 7; // 2 magic + 2 version + 3 length prefixes

        public static byte[] Encode(CoopConnectionApprovalPayload payload)
        {
            byte[] buildBytes = Encoding.UTF8.GetBytes(ClampString(payload.BuildTag, 32));
            byte[] checksumBytes = Encoding.UTF8.GetBytes(ClampString(payload.BalanceChecksum, 64));
            byte[] nameBytes = Encoding.UTF8.GetBytes(ClampString(payload.PlayerName, 32));

            int totalLength = MinHeaderBytes + buildBytes.Length + checksumBytes.Length + nameBytes.Length;
            if (totalLength > MaxPayloadBytes)
                throw new ArgumentException("Approval payload exceeds MaxPayloadBytes.", nameof(payload));

            var buffer = new byte[totalLength];
            int cursor = 0;

            buffer[cursor++] = Magic0;
            buffer[cursor++] = Magic1;
            buffer[cursor++] = (byte)(payload.ProtocolVersion & 0xFF);
            buffer[cursor++] = (byte)((payload.ProtocolVersion >> 8) & 0xFF);

            WriteBlock(buffer, ref cursor, buildBytes);
            WriteBlock(buffer, ref cursor, checksumBytes);
            WriteBlock(buffer, ref cursor, nameBytes);

            return buffer;
        }

        public static bool TryDecode(byte[] data, out CoopConnectionApprovalPayload payload)
        {
            payload = default;
            if (data == null || data.Length < MinHeaderBytes || data.Length > MaxPayloadBytes)
                return false;

            if (data[0] != Magic0 || data[1] != Magic1)
                return false;

            ushort version = (ushort)(data[2] | (data[3] << 8));
            int cursor = 4;

            if (!TryReadBlock(data, ref cursor, 32, out string buildTag))
                return false;
            if (!TryReadBlock(data, ref cursor, 64, out string checksum))
                return false;
            if (!TryReadBlock(data, ref cursor, 32, out string playerName))
                return false;

            if (cursor != data.Length)
                return false;

            payload = new CoopConnectionApprovalPayload(version, buildTag, checksum, playerName);
            return true;
        }

        private static void WriteBlock(byte[] buffer, ref int cursor, byte[] block)
        {
            buffer[cursor++] = (byte)block.Length;
            if (block.Length > 0)
            {
                Buffer.BlockCopy(block, 0, buffer, cursor, block.Length);
                cursor += block.Length;
            }
        }

        private static bool TryReadBlock(byte[] data, ref int cursor, int maxBytes, out string value)
        {
            value = string.Empty;
            if (cursor >= data.Length)
                return false;

            int len = data[cursor++];
            if (len > maxBytes || cursor + len > data.Length)
                return false;

            value = len == 0 ? string.Empty : Encoding.UTF8.GetString(data, cursor, len);
            cursor += len;
            return true;
        }

        private static string ClampString(string input, int maxBytes)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            string trimmed = input.Trim();
            while (Encoding.UTF8.GetByteCount(trimmed) > maxBytes && trimmed.Length > 0)
                trimmed = trimmed.Substring(0, trimmed.Length - 1);

            return trimmed;
        }
    }

    /// <summary>
    /// Host-authoritative zero-GC slot & handshake evaluator for 1-4P NGO sessions.
    /// </summary>
    public sealed class CoopConnectionApprovalEvaluator
    {
        private readonly string _expectedBalanceChecksum;
        private readonly ushort _expectedProtocolVersion;
        private readonly string _expectedBuildTag;
        private readonly ulong[] _slotClientIds = new ulong[4];
        private readonly bool[] _slotOccupied = new bool[4];

        public int MaxPlayers { get; }

        public int ActivePlayerCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxPlayers; i++)
                {
                    if (_slotOccupied[i])
                        count++;
                }
                return count;
            }
        }

        public CoopConnectionApprovalEvaluator(
            string expectedBalanceChecksum,
            ushort expectedProtocolVersion = CoopConnectionApprovalCodec.CurrentProtocolVersion,
            string expectedBuildTag = CoopConnectionApprovalCodec.DefaultBuildTag,
            int maxPlayers = 4)
        {
            if (string.IsNullOrWhiteSpace(expectedBalanceChecksum) || expectedBalanceChecksum.Trim().Length != 64)
                throw new ArgumentException("Expected 64-character SHA-256 BalanceCatalog checksum.", nameof(expectedBalanceChecksum));

            _expectedBalanceChecksum = expectedBalanceChecksum.Trim();
            _expectedProtocolVersion = expectedProtocolVersion;
            _expectedBuildTag = string.IsNullOrWhiteSpace(expectedBuildTag)
                ? CoopConnectionApprovalCodec.DefaultBuildTag
                : expectedBuildTag.Trim();
            MaxPlayers = Math.Max(1, Math.Min(4, maxPlayers));
        }

        public CoopConnectionApprovalDecision Evaluate(
            ulong clientId,
            byte[] rawPayload,
            int currentWave,
            bool isHostLocalClient,
            bool isAcceptingConnections = true)
        {
            if (!isAcceptingConnections && !isHostLocalClient)
                return Reject(CoopConnectionRejectionReason.SessionNotAccepting, "SessionNotAccepting");

            if (TryGetSlot(clientId, out _))
                return Reject(CoopConnectionRejectionReason.DuplicateClient, "DuplicateClient");

            if (!CoopConnectionApprovalCodec.TryDecode(rawPayload, out CoopConnectionApprovalPayload payload))
                return Reject(CoopConnectionRejectionReason.InvalidPayload, "InvalidPayload");

            if (payload.ProtocolVersion != _expectedProtocolVersion ||
                !string.Equals(payload.BuildTag, _expectedBuildTag, StringComparison.Ordinal))
            {
                return Reject(
                    CoopConnectionRejectionReason.ProtocolVersionMismatch,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "ProtocolMismatch:Expected={0}/{1},Got={2}/{3}",
                        _expectedProtocolVersion,
                        _expectedBuildTag,
                        payload.ProtocolVersion,
                        payload.BuildTag));
            }

            if (payload.BalanceChecksum.Length != 64 ||
                !string.Equals(payload.BalanceChecksum, _expectedBalanceChecksum, StringComparison.OrdinalIgnoreCase))
            {
                return Reject(CoopConnectionRejectionReason.BalanceChecksumMismatch, "BalanceChecksumMismatch");
            }

            if (!isHostLocalClient && currentWave > CoopConnectionApprovalCodec.MaxLateJoinWave)
            {
                return Reject(
                    CoopConnectionRejectionReason.LateJoinWindowClosed,
                    string.Format(CultureInfo.InvariantCulture, "LateJoinWindowClosed:Wave={0}", currentWave));
            }

            int freeIndex = FindFreeSlotIndex(preferSlotZero: isHostLocalClient);
            if (freeIndex < 0)
                return Reject(CoopConnectionRejectionReason.MatchFull, "MatchFull");

            _slotOccupied[freeIndex] = true;
            _slotClientIds[freeIndex] = clientId;
            return new CoopConnectionApprovalDecision(true, freeIndex + 1, CoopConnectionRejectionReason.None, string.Empty);
        }

        public bool ReleaseSlot(ulong clientId)
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_slotOccupied[i] && _slotClientIds[i] == clientId)
                {
                    _slotOccupied[i] = false;
                    _slotClientIds[i] = 0UL;
                    return true;
                }
            }
            return false;
        }

        public bool TryGetSlot(ulong clientId, out int slot)
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                if (_slotOccupied[i] && _slotClientIds[i] == clientId)
                {
                    slot = i + 1;
                    return true;
                }
            }
            slot = 0;
            return false;
        }

        public void Reset()
        {
            for (int i = 0; i < _slotOccupied.Length; i++)
            {
                _slotOccupied[i] = false;
                _slotClientIds[i] = 0UL;
            }
        }

        private int FindFreeSlotIndex(bool preferSlotZero)
        {
            if (preferSlotZero && !_slotOccupied[0])
                return 0;

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (!_slotOccupied[i])
                    return i;
            }
            return -1;
        }

        private static CoopConnectionApprovalDecision Reject(CoopConnectionRejectionReason reason, string reasonText)
        {
            return new CoopConnectionApprovalDecision(false, 0, reason, reasonText);
        }
    }
}
