using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    public enum TacticalPingType : byte
    {
        NeedHelp = 0,
        GroupUp = 1,
        PowerRelay = 2,
        NeedAmmo = 3,
        HighThreat = 4,
        Exfil = 5
    }

    public enum TacticalPingCompassDirection : byte
    {
        N = 0,
        NE = 1,
        E = 2,
        SE = 3,
        S = 4,
        SW = 5,
        W = 6,
        NW = 7
    }

    /// <summary>
    /// Fixed 10-byte quantized tactical ping wire packet (S035 WP-01).
    /// Layout: [0]=PlayerSlot, [1]=PingType, [2..3]=QuantizedPosX, [4..5]=QuantizedPosY,
    /// [6..7]=QuantizedPosZ, [8..9]=TargetEntityId (all multi-byte fields little-endian).
    /// </summary>
    public readonly struct TacticalPingPacket : IEquatable<TacticalPingPacket>
    {
        public const int ByteSize = 10;
        public const float QuantizationStepMeters = 0.05f;
        public const float InverseQuantizationStep = 20.0f;

        public byte PlayerSlot { get; }
        public byte PingType { get; }
        public short QuantizedPosX { get; }
        public short QuantizedPosY { get; }
        public short QuantizedPosZ { get; }
        public ushort TargetEntityId { get; }

        public TacticalPingType Type => PingType <= (byte)TacticalPingType.Exfil
            ? (TacticalPingType)PingType
            : TacticalPingType.GroupUp;

        public float WorldPosX => QuantizedPosX * QuantizationStepMeters;
        public float WorldPosY => QuantizedPosY * QuantizationStepMeters;
        public float WorldPosZ => QuantizedPosZ * QuantizationStepMeters;

        public TacticalPingPacket(
            byte playerSlot,
            byte pingType,
            short quantizedPosX,
            short quantizedPosY,
            short quantizedPosZ,
            ushort targetEntityId)
        {
            PlayerSlot = playerSlot;
            PingType = pingType;
            QuantizedPosX = quantizedPosX;
            QuantizedPosY = quantizedPosY;
            QuantizedPosZ = quantizedPosZ;
            TargetEntityId = targetEntityId;
        }

        public static short QuantizeCoordinate(float meters)
        {
            if (float.IsNaN(meters) || float.IsInfinity(meters))
                return 0;

            double scaled = Math.Round((double)meters * InverseQuantizationStep, MidpointRounding.AwayFromZero);
            if (scaled >= short.MaxValue)
                return short.MaxValue;
            if (scaled <= short.MinValue)
                return short.MinValue;
            return (short)scaled;
        }

        public static TacticalPingPacket FromWorldPosition(
            byte playerSlot,
            TacticalPingType type,
            float worldX,
            float worldY,
            float worldZ,
            ushort targetEntityId = 0)
        {
            byte clampedSlot = playerSlot < TacticalPingRateLimiter.MaxPlayers ? playerSlot : (byte)0;
            byte typeByte = (byte)type <= (byte)TacticalPingType.Exfil ? (byte)type : (byte)TacticalPingType.GroupUp;
            return new TacticalPingPacket(
                clampedSlot,
                typeByte,
                QuantizeCoordinate(worldX),
                QuantizeCoordinate(worldY),
                QuantizeCoordinate(worldZ),
                targetEntityId);
        }

        public int Serialize(Span<byte> destination)
        {
            if (destination.Length < ByteSize)
                throw new ArgumentException($"Destination span must be at least {ByteSize} bytes.", nameof(destination));

            destination[0] = PlayerSlot;
            destination[1] = PingType;

            unchecked
            {
                ushort ux = (ushort)QuantizedPosX;
                ushort uy = (ushort)QuantizedPosY;
                ushort uz = (ushort)QuantizedPosZ;

                destination[2] = (byte)(ux & 0xFF);
                destination[3] = (byte)((ux >> 8) & 0xFF);
                destination[4] = (byte)(uy & 0xFF);
                destination[5] = (byte)((uy >> 8) & 0xFF);
                destination[6] = (byte)(uz & 0xFF);
                destination[7] = (byte)((uz >> 8) & 0xFF);
                destination[8] = (byte)(TargetEntityId & 0xFF);
                destination[9] = (byte)((TargetEntityId >> 8) & 0xFF);
            }

            return ByteSize;
        }

        public static bool TryDeserialize(ReadOnlySpan<byte> source, out TacticalPingPacket packet)
        {
            if (source.Length < ByteSize)
            {
                packet = default;
                return false;
            }

            byte playerSlot = source[0];
            byte pingType = source[1];
            if (playerSlot >= TacticalPingRateLimiter.MaxPlayers || pingType > (byte)TacticalPingType.Exfil)
            {
                packet = default;
                return false;
            }

            unchecked
            {
                short qx = (short)(source[2] | (source[3] << 8));
                short qy = (short)(source[4] | (source[5] << 8));
                short qz = (short)(source[6] | (source[7] << 8));
                ushort targetId = (ushort)(source[8] | (source[9] << 8));
                packet = new TacticalPingPacket(playerSlot, pingType, qx, qy, qz, targetId);
            }

            return true;
        }

        public string ToInvariantTelemetryString()
        {
            return "P" + (PlayerSlot + 1).ToString(CultureInfo.InvariantCulture)
                + ":" + Type.ToString()
                + "@(" + WorldPosX.ToString("F2", CultureInfo.InvariantCulture)
                + "," + WorldPosY.ToString("F2", CultureInfo.InvariantCulture)
                + "," + WorldPosZ.ToString("F2", CultureInfo.InvariantCulture)
                + ")#" + TargetEntityId.ToString(CultureInfo.InvariantCulture);
        }

        public bool Equals(TacticalPingPacket other)
        {
            return PlayerSlot == other.PlayerSlot
                && PingType == other.PingType
                && QuantizedPosX == other.QuantizedPosX
                && QuantizedPosY == other.QuantizedPosY
                && QuantizedPosZ == other.QuantizedPosZ
                && TargetEntityId == other.TargetEntityId;
        }

        public override bool Equals(object obj) => obj is TacticalPingPacket other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PlayerSlot;
                hash = (hash * 397) ^ PingType;
                hash = (hash * 397) ^ QuantizedPosX;
                hash = (hash * 397) ^ QuantizedPosY;
                hash = (hash * 397) ^ QuantizedPosZ;
                hash = (hash * 397) ^ TargetEntityId;
                return hash;
            }
        }

        public static bool operator ==(TacticalPingPacket left, TacticalPingPacket right) => left.Equals(right);
        public static bool operator !=(TacticalPingPacket left, TacticalPingPacket right) => !left.Equals(right);
    }

    /// <summary>
    /// Host-authoritative zero-allocation sliding-window anti-spam limiter (max 3 pings / 4.0s per player slot).
    /// </summary>
    public sealed class TacticalPingRateLimiter
    {
        public const int MaxPlayers = 4;
        public const int MaxPingsPerWindow = 3;
        public const float WindowSeconds = 4.0f;

        private readonly float[] _timestamps = new float[MaxPlayers * MaxPingsPerWindow];
        private readonly bool[] _occupied = new bool[MaxPlayers * MaxPingsPerWindow];

        public bool TryConsume(int playerSlot, float nowSeconds)
        {
            if (playerSlot < 0 || playerSlot >= MaxPlayers || float.IsNaN(nowSeconds) || float.IsInfinity(nowSeconds))
                return false;

            int baseIdx = playerSlot * MaxPingsPerWindow;
            int activeCount = 0;
            int firstFreeIdx = -1;

            for (int i = 0; i < MaxPingsPerWindow; i++)
            {
                int idx = baseIdx + i;
                if (_occupied[idx])
                {
                    float ts = _timestamps[idx];
                    if (nowSeconds - ts >= WindowSeconds || nowSeconds < ts)
                    {
                        _occupied[idx] = false;
                        _timestamps[idx] = 0f;
                        if (firstFreeIdx < 0)
                            firstFreeIdx = idx;
                    }
                    else
                    {
                        activeCount++;
                    }
                }
                else if (firstFreeIdx < 0)
                {
                    firstFreeIdx = idx;
                }
            }

            if (activeCount >= MaxPingsPerWindow || firstFreeIdx < 0)
                return false;

            _occupied[firstFreeIdx] = true;
            _timestamps[firstFreeIdx] = nowSeconds;
            return true;
        }

        public int GetRemainingQuota(int playerSlot, float nowSeconds)
        {
            if (playerSlot < 0 || playerSlot >= MaxPlayers || float.IsNaN(nowSeconds) || float.IsInfinity(nowSeconds))
                return 0;

            int baseIdx = playerSlot * MaxPingsPerWindow;
            int activeCount = 0;
            for (int i = 0; i < MaxPingsPerWindow; i++)
            {
                int idx = baseIdx + i;
                if (!_occupied[idx])
                    continue;

                float ts = _timestamps[idx];
                if (nowSeconds - ts >= WindowSeconds || nowSeconds < ts)
                    continue;

                activeCount++;
            }

            int remaining = MaxPingsPerWindow - activeCount;
            return remaining > 0 ? remaining : 0;
        }

        public float GetCooldownRemainingSeconds(int playerSlot, float nowSeconds)
        {
            if (playerSlot < 0 || playerSlot >= MaxPlayers || float.IsNaN(nowSeconds) || float.IsInfinity(nowSeconds))
                return 0f;

            int baseIdx = playerSlot * MaxPingsPerWindow;
            int activeCount = 0;
            float oldestActive = float.MaxValue;

            for (int i = 0; i < MaxPingsPerWindow; i++)
            {
                int idx = baseIdx + i;
                if (!_occupied[idx])
                    continue;

                float ts = _timestamps[idx];
                if (nowSeconds - ts >= WindowSeconds || nowSeconds < ts)
                    continue;

                activeCount++;
                if (ts < oldestActive)
                    oldestActive = ts;
            }

            if (activeCount < MaxPingsPerWindow)
                return 0f;

            float remaining = (oldestActive + WindowSeconds) - nowSeconds;
            return remaining > 0f ? remaining : 0f;
        }

        public void Reset()
        {
            Array.Clear(_timestamps, 0, _timestamps.Length);
            Array.Clear(_occupied, 0, _occupied.Length);
        }

        public void ResetPlayer(int playerSlot)
        {
            if (playerSlot < 0 || playerSlot >= MaxPlayers)
                return;

            int baseIdx = playerSlot * MaxPingsPerWindow;
            for (int i = 0; i < MaxPingsPerWindow; i++)
            {
                _timestamps[baseIdx + i] = 0f;
                _occupied[baseIdx + i] = false;
            }
        }
    }

    /// <summary>
    /// Deterministic tap-vs-hold threshold (0.18s), 6-slice radial angle math,
    /// compass octant computation, audio callout parameters, and pre-baked zero-GC subtitles.
    /// </summary>
    public static class TacticalPingInputMath
    {
        public const float HoldThresholdSeconds = 0.18f;
        public const float RadialDeadzoneRadius = 0.22f;
        public const int SliceCount = 6;
        public const float SliceArcDegrees = 60.0f;

        private const int CompassCount = 8;

        private static readonly string[] DisplayLabels =
        {
            "NEED HELP",
            "GROUP UP",
            "POWER / RELAY",
            "NEED AMMO",
            "HIGH THREAT",
            "EXFIL"
        };

        private static readonly string[] CompassLabels =
        {
            "N", "NE", "E", "SE", "S", "SW", "W", "NW"
        };

        private static readonly float[] CalloutPitches =
        {
            1.28f, // NeedHelp
            1.00f, // GroupUp
            1.12f, // PowerRelay
            0.90f, // NeedAmmo
            0.78f, // HighThreat
            1.20f  // Exfil
        };

        private static readonly string[] AudioCueKeys =
        {
            "Ping_NeedHelp",
            "Ping_GroupUp",
            "Ping_PowerRelay",
            "Ping_NeedAmmo",
            "Ping_HighThreat",
            "Ping_Exfil"
        };

        private static readonly string[] SubtitleTable = BuildPrebakedSubtitleTable();

        public static bool IsHoldGesture(float heldSeconds)
        {
            if (float.IsNaN(heldSeconds) || float.IsInfinity(heldSeconds))
                return false;
            return heldSeconds >= HoldThresholdSeconds;
        }

        public static bool TrySelectRadialSlice(float offsetX, float offsetY, out TacticalPingType pingType)
        {
            if (float.IsNaN(offsetX) || float.IsInfinity(offsetX) ||
                float.IsNaN(offsetY) || float.IsInfinity(offsetY))
            {
                pingType = TacticalPingType.GroupUp;
                return false;
            }

            float radiusSq = offsetX * offsetX + offsetY * offsetY;
            if (radiusSq < RadialDeadzoneRadius * RadialDeadzoneRadius)
            {
                pingType = TacticalPingType.GroupUp;
                return false;
            }

            double deg = Math.Atan2(offsetX, offsetY) * (180.0 / Math.PI);
            if (deg < 0.0)
                deg += 360.0;

            double shifted = (deg + 30.0) % 360.0;
            int sliceIndex = (int)Math.Floor(shifted / SliceArcDegrees);
            if (sliceIndex < 0) sliceIndex = 0;
            if (sliceIndex >= SliceCount) sliceIndex = SliceCount - 1;

            pingType = (TacticalPingType)sliceIndex;
            return true;
        }

        public static float GetSliceCenterAngleDegrees(TacticalPingType type)
        {
            int idx = (int)type;
            if (idx < 0 || idx >= SliceCount)
                return 0f;
            return idx * SliceArcDegrees;
        }

        public static TacticalPingCompassDirection ComputeCompassDirection(float deltaX, float deltaZ)
        {
            if (float.IsNaN(deltaX) || float.IsInfinity(deltaX) ||
                float.IsNaN(deltaZ) || float.IsInfinity(deltaZ))
            {
                return TacticalPingCompassDirection.N;
            }

            if (Math.Abs(deltaX) < 0.0001f && Math.Abs(deltaZ) < 0.0001f)
                return TacticalPingCompassDirection.N;

            double deg = Math.Atan2(deltaX, deltaZ) * (180.0 / Math.PI);
            if (deg < 0.0)
                deg += 360.0;

            double shifted = (deg + 22.5) % 360.0;
            int octant = (int)Math.Floor(shifted / 45.0);
            if (octant < 0) octant = 0;
            if (octant >= CompassCount) octant = CompassCount - 1;
            return (TacticalPingCompassDirection)octant;
        }

        public static string GetDisplayLabel(TacticalPingType type)
        {
            int idx = (int)type;
            if (idx < 0 || idx >= SliceCount)
                return DisplayLabels[(int)TacticalPingType.GroupUp];
            return DisplayLabels[idx];
        }

        public static string GetCompassLabel(TacticalPingCompassDirection direction)
        {
            int idx = (int)direction;
            if (idx < 0 || idx >= CompassCount)
                return CompassLabels[0];
            return CompassLabels[idx];
        }

        public static float GetCalloutPitch(TacticalPingType type)
        {
            int idx = (int)type;
            if (idx < 0 || idx >= SliceCount)
                return 1.0f;
            return CalloutPitches[idx];
        }

        public static string GetAudioCueKey(TacticalPingType type)
        {
            int idx = (int)type;
            if (idx < 0 || idx >= SliceCount)
                return AudioCueKeys[(int)TacticalPingType.GroupUp];
            return AudioCueKeys[idx];
        }

        public static string GetPrebakedSubtitle(
            byte playerSlot,
            TacticalPingCompassDirection direction,
            TacticalPingType type)
        {
            int slotIdx = playerSlot < TacticalPingRateLimiter.MaxPlayers ? playerSlot : 0;
            int dirIdx = (int)direction >= 0 && (int)direction < CompassCount ? (int)direction : 0;
            int typeIdx = (int)type >= 0 && (int)type < SliceCount ? (int)type : (int)TacticalPingType.GroupUp;

            int flatIdx = ((slotIdx * CompassCount) + dirIdx) * SliceCount + typeIdx;
            return SubtitleTable[flatIdx];
        }

        private static string[] BuildPrebakedSubtitleTable()
        {
            var table = new string[TacticalPingRateLimiter.MaxPlayers * CompassCount * SliceCount];
            for (int slot = 0; slot < TacticalPingRateLimiter.MaxPlayers; slot++)
            {
                for (int dir = 0; dir < CompassCount; dir++)
                {
                    for (int type = 0; type < SliceCount; type++)
                    {
                        int flatIdx = ((slot * CompassCount) + dir) * SliceCount + type;
                        table[flatIdx] = "[P" + (slot + 1).ToString(CultureInfo.InvariantCulture)
                            + " · " + CompassLabels[dir] + "] " + DisplayLabels[type];
                    }
                }
            }
            return table;
        }
    }
}
