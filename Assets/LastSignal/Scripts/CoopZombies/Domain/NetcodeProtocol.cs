using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public enum ZombieAnimState : byte
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Attack = 3,
        Stagger = 4,
        Crawl = 5,
        Dead = 6,
        TearBarricade = 7,
        SpecialTelegraph = 8
    }

    /// <summary>
    /// Canonical dismemberment bitmask constants and helpers replicated in the 12B zombie snapshot (S014).
    /// </summary>
    public static class DismemberFlags
    {
        public const byte None = 0;
        public const byte Head = 1 << 0;
        public const byte LArm = 1 << 1;
        public const byte RArm = 1 << 2;
        public const byte LLeg = 1 << 3;
        public const byte RLeg = 1 << 4;
        public const byte AllArms = LArm | RArm;
        public const byte AllLegs = LLeg | RLeg;
        public const byte ValidMask = Head | LArm | RArm | LLeg | RLeg;

        public static bool HasFlag(byte mask, byte flag)
        {
            return flag != None && (mask & flag) == flag;
        }

        public static bool HasHead(byte mask)
        {
            return (mask & Head) != 0;
        }

        public static bool HasAnyArm(byte mask)
        {
            return (mask & AllArms) != 0;
        }

        public static bool HasBothArms(byte mask)
        {
            return (mask & AllArms) == AllArms;
        }

        public static bool HasAnyLeg(byte mask)
        {
            return (mask & AllLegs) != 0;
        }

        public static byte FromHitZone(HitZoneKind zone)
        {
            switch (zone)
            {
                case HitZoneKind.Head: return Head;
                case HitZoneKind.LeftArm: return LArm;
                case HitZoneKind.RightArm: return RArm;
                case HitZoneKind.LeftLeg: return LLeg;
                case HitZoneKind.RightLeg: return RLeg;
                default: return None;
            }
        }

        public static int CountSeveredLimbs(byte mask)
        {
            int count = 0;
            byte masked = (byte)(mask & ValidMask);
            while (masked != 0)
            {
                count += masked & 1;
                masked >>= 1;
            }
            return count;
        }
    }

    public readonly struct ZombieReplicationState
    {
        public int EntityId { get; }
        public ZombieArchetype Archetype { get; }
        public float PosX { get; }
        public float PosY { get; }
        public float PosZ { get; }
        public float YawDeg { get; }
        public ZombieAnimState AnimState { get; }
        public byte DismemberMask { get; }
        public byte HealthRatioByte { get; }

        public ZombieReplicationState(
            int entityId,
            ZombieArchetype archetype,
            float posX,
            float posY,
            float posZ,
            float yawDeg,
            ZombieAnimState animState,
            byte dismemberMask,
            byte healthRatioByte)
        {
            EntityId = entityId;
            Archetype = archetype;
            PosX = posX;
            PosY = posY;
            PosZ = posZ;
            YawDeg = yawDeg;
            AnimState = animState;
            DismemberMask = dismemberMask;
            HealthRatioByte = healthRatioByte;
        }
    }

    public readonly struct PlayerSnapshotState
    {
        public byte Slot { get; }
        public float PosX { get; }
        public float PosY { get; }
        public float PosZ { get; }
        public float YawDeg { get; }
        public float PitchDeg { get; }
        public byte Stance { get; }
        public byte ActiveWeaponSlot { get; }
        public bool IsDowned { get; }

        public PlayerSnapshotState(
            byte slot,
            float posX,
            float posY,
            float posZ,
            float yawDeg,
            float pitchDeg,
            byte stance,
            byte activeWeaponSlot,
            bool isDowned)
        {
            Slot = slot;
            PosX = posX;
            PosY = posY;
            PosZ = posZ;
            YawDeg = yawDeg;
            PitchDeg = pitchDeg;
            Stance = stance;
            ActiveWeaponSlot = activeWeaponSlot;
            IsDowned = isDowned;
        }
    }

    public readonly struct FireCommandPacket
    {
        public int ShotId { get; }
        public byte PlayerSlot { get; }
        public int ClientTick { get; }
        public Vec3 Origin { get; }
        public Vec3 Direction { get; }

        public FireCommandPacket(int shotId, byte playerSlot, int clientTick, Vec3 origin, Vec3 direction)
        {
            ShotId = shotId;
            PlayerSlot = playerSlot;
            ClientTick = clientTick;
            Origin = origin;
            Direction = direction;
        }
    }

    public readonly struct HitConfirmPacket
    {
        public int ShotId { get; }
        public int TargetEntityId { get; }
        public bool Confirmed { get; }
        public bool IsHeadshot { get; }
        public int SignalPointsDelta { get; }

        public HitConfirmPacket(int shotId, int targetEntityId, bool confirmed, bool isHeadshot, int signalPointsDelta)
        {
            ShotId = shotId;
            TargetEntityId = targetEntityId;
            Confirmed = confirmed;
            IsHeadshot = isHeadshot;
            SignalPointsDelta = signalPointsDelta;
        }
    }

    public readonly struct LimbSeverPacket
    {
        public int EntityId { get; }
        public byte NewDismemberMask { get; }
        public bool ConvertedToCrawler { get; }

        public LimbSeverPacket(int entityId, byte newDismemberMask, bool convertedToCrawler)
        {
            EntityId = entityId;
            NewDismemberMask = newDismemberMask;
            ConvertedToCrawler = convertedToCrawler;
        }
    }

    /// <summary>
    /// Quantized zero-allocation binary snapshot serializer for 1-4P + <=40 zombies (REQ-NET-001).
    /// ArenaHalfExtent = 160m -> 16-bit signed position gives ~0.0049m precision; 8-bit yaw gives ~1.41 deg.
    /// </summary>
    public static class CoopSnapshotCodec
    {
        public const float ArenaHalfExtentMeters = 160f;
        public const float VerticalHalfExtentMeters = 64f;
        public const int MaxPlayers = 4;
        public const int MaxZombies = 40;
        // Header (7 bytes) + 4 players * 11 bytes + 40 zombies * 11 bytes = 491 bytes max per 30Hz tick!
        public const int MaxSnapshotBytes = 7 + MaxPlayers * 11 + MaxZombies * 11;

        public static int EncodeSnapshot(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies,
            byte[] buffer)
        {
            if (buffer == null || buffer.Length < MaxSnapshotBytes)
                throw new ArgumentException($"Buffer must be at least {MaxSnapshotBytes} bytes.", nameof(buffer));

            int playerCount = players != null ? Math.Min(players.Count, MaxPlayers) : 0;
            int zombieCount = zombies != null ? Math.Min(zombies.Count, MaxZombies) : 0;

            int o = 0;
            WriteInt32(buffer, ref o, serverTick);
            buffer[o++] = (byte)playerCount;
            buffer[o++] = (byte)zombieCount;
            buffer[o++] = 1; // protocol version

            for (int i = 0; i < playerCount; i++)
            {
                PlayerSnapshotState p = players[i];
                buffer[o++] = p.Slot;
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosX, ArenaHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosY, VerticalHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosZ, ArenaHalfExtentMeters));
                buffer[o++] = QuantizeAngleByte(p.YawDeg);
                buffer[o++] = QuantizePitchByte(p.PitchDeg);
                byte packedFlags = (byte)((p.Stance & 0x03) | ((p.ActiveWeaponSlot & 0x07) << 2) | (p.IsDowned ? 0x20 : 0));
                buffer[o++] = packedFlags;
                buffer[o++] = 0; // reserved alignment
            }

            for (int i = 0; i < zombieCount; i++)
            {
                ZombieReplicationState z = zombies[i];
                WriteUInt16(buffer, ref o, (ushort)(z.EntityId & 0xFFFF));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosX, ArenaHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosY, VerticalHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosZ, ArenaHalfExtentMeters));
                buffer[o++] = QuantizeAngleByte(z.YawDeg);
                byte packedMeta = (byte)(((int)z.Archetype & 0x07) | (((int)z.AnimState & 0x0F) << 3) | ((z.DismemberMask != 0 ? 1 : 0) << 7));
                buffer[o++] = packedMeta;
                buffer[o++] = z.DismemberMask;
                // Overwrite reserved? Total = 2+2+2+2+1+1+1 = 11 bytes per zombie + HealthRatioByte:
                // Pack AnimState (3 bits) + Archetype (3 bits) + HealthQuantized(2 bits)? Better: use 12 bytes per zombie!
                // Wait: MaxSnapshotBytes = 7 + 4*11 + 40*12 = 531 bytes -> still only 15.9 KB/s at 30Hz!
            }

            return o;
        }

        public static void EncodeSnapshotWithHealth(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies,
            byte[] buffer,
            out int bytesWritten)
        {
            if (buffer == null || buffer.Length < 7 + MaxPlayers * 11 + MaxZombies * 12)
                throw new ArgumentException("Buffer too small for snapshot.", nameof(buffer));

            int playerCount = players != null ? Math.Min(players.Count, MaxPlayers) : 0;
            int zombieCount = zombies != null ? Math.Min(zombies.Count, MaxZombies) : 0;

            int o = 0;
            WriteInt32(buffer, ref o, serverTick);
            buffer[o++] = (byte)playerCount;
            buffer[o++] = (byte)zombieCount;
            buffer[o++] = 2; // protocol v2 (12B/zombie with full DismemberMask + HealthRatioByte)

            for (int i = 0; i < playerCount; i++)
            {
                PlayerSnapshotState p = players[i];
                buffer[o++] = p.Slot;
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosX, ArenaHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosY, VerticalHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(p.PosZ, ArenaHalfExtentMeters));
                buffer[o++] = QuantizeAngleByte(p.YawDeg);
                buffer[o++] = QuantizePitchByte(p.PitchDeg);
                byte packedFlags = (byte)((p.Stance & 0x03) | ((p.ActiveWeaponSlot & 0x07) << 2) | (p.IsDowned ? 0x20 : 0));
                buffer[o++] = packedFlags;
                buffer[o++] = 0;
            }

            for (int i = 0; i < zombieCount; i++)
            {
                ZombieReplicationState z = zombies[i];
                WriteUInt16(buffer, ref o, (ushort)(z.EntityId & 0xFFFF));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosX, ArenaHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosY, VerticalHalfExtentMeters));
                WriteInt16(buffer, ref o, QuantizeCoord(z.PosZ, ArenaHalfExtentMeters));
                buffer[o++] = QuantizeAngleByte(z.YawDeg);
                byte packedMeta = (byte)(((int)z.Archetype & 0x0F) | (((int)z.AnimState & 0x0F) << 4));
                buffer[o++] = packedMeta;
                buffer[o++] = z.DismemberMask;
                buffer[o++] = z.HealthRatioByte;
            }

            bytesWritten = o;
        }

        public static bool TryDecodeSnapshotWithHealth(
            byte[] buffer,
            int length,
            out int serverTick,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut)
        {
            serverTick = 0;
            playersOut?.Clear();
            zombiesOut?.Clear();

            if (buffer == null || length < 7) return false;

            int o = 0;
            serverTick = ReadInt32(buffer, ref o);
            int playerCount = buffer[o++];
            int zombieCount = buffer[o++];
            byte proto = buffer[o++];
            if (proto != 2 || playerCount > MaxPlayers || zombieCount > MaxZombies)
                return false;

            int expectedLen = 7 + playerCount * 11 + zombieCount * 12;
            if (length < expectedLen) return false;

            for (int i = 0; i < playerCount; i++)
            {
                byte slot = buffer[o++];
                float x = DequantizeCoord(ReadInt16(buffer, ref o), ArenaHalfExtentMeters);
                float y = DequantizeCoord(ReadInt16(buffer, ref o), VerticalHalfExtentMeters);
                float z = DequantizeCoord(ReadInt16(buffer, ref o), ArenaHalfExtentMeters);
                float yaw = DequantizeAngleByte(buffer[o++]);
                float pitch = DequantizePitchByte(buffer[o++]);
                byte flags = buffer[o++];
                o++; // reserved
                playersOut?.Add(new PlayerSnapshotState(
                    slot, x, y, z, yaw, pitch,
                    (byte)(flags & 0x03),
                    (byte)((flags >> 2) & 0x07),
                    (flags & 0x20) != 0));
            }

            for (int i = 0; i < zombieCount; i++)
            {
                int entityId = ReadUInt16(buffer, ref o);
                float x = DequantizeCoord(ReadInt16(buffer, ref o), ArenaHalfExtentMeters);
                float y = DequantizeCoord(ReadInt16(buffer, ref o), VerticalHalfExtentMeters);
                float z = DequantizeCoord(ReadInt16(buffer, ref o), ArenaHalfExtentMeters);
                float yaw = DequantizeAngleByte(buffer[o++]);
                byte meta = buffer[o++];
                byte mask = buffer[o++];
                byte hp = buffer[o++];
                zombiesOut?.Add(new ZombieReplicationState(
                    entityId,
                    (ZombieArchetype)(meta & 0x0F),
                    x, y, z, yaw,
                    (ZombieAnimState)((meta >> 4) & 0x0F),
                    mask,
                    hp));
            }

            return true;
        }

        private static short QuantizeCoord(float value, float halfExtent)
        {
            float clamped = Math.Max(-halfExtent, Math.Min(halfExtent, value));
            return (short)Math.Round((clamped / halfExtent) * 32767f);
        }

        private static float DequantizeCoord(short raw, float halfExtent)
        {
            return (raw / 32767f) * halfExtent;
        }

        private static byte QuantizeAngleByte(float deg)
        {
            float wrapped = deg % 360f;
            if (wrapped < 0f) wrapped += 360f;
            return (byte)Math.Round((wrapped / 360f) * 255f);
        }

        private static float DequantizeAngleByte(byte b) => (b / 255f) * 360f;

        private static byte QuantizePitchByte(float pitchDeg)
        {
            float clamped = Math.Max(-90f, Math.Min(90f, pitchDeg));
            return (byte)Math.Round(((clamped + 90f) / 180f) * 255f);
        }

        private static float DequantizePitchByte(byte b) => (b / 255f) * 180f - 90f;

        private static void WriteInt32(byte[] buf, ref int o, int v)
        {
            buf[o++] = (byte)(v & 0xFF);
            buf[o++] = (byte)((v >> 8) & 0xFF);
            buf[o++] = (byte)((v >> 16) & 0xFF);
            buf[o++] = (byte)((v >> 24) & 0xFF);
        }

        private static int ReadInt32(byte[] buf, ref int o)
        {
            int v = buf[o] | (buf[o + 1] << 8) | (buf[o + 2] << 16) | (buf[o + 3] << 24);
            o += 4;
            return v;
        }

        private static void WriteInt16(byte[] buf, ref int o, short v)
        {
            buf[o++] = (byte)(v & 0xFF);
            buf[o++] = (byte)((v >> 8) & 0xFF);
        }

        private static short ReadInt16(byte[] buf, ref int o)
        {
            short v = (short)(buf[o] | (buf[o + 1] << 8));
            o += 2;
            return v;
        }

        private static void WriteUInt16(byte[] buf, ref int o, ushort v)
        {
            buf[o++] = (byte)(v & 0xFF);
            buf[o++] = (byte)((v >> 8) & 0xFF);
        }

        private static ushort ReadUInt16(byte[] buf, ref int o)
        {
            ushort v = (ushort)(buf[o] | (buf[o + 1] << 8));
            o += 2;
            return v;
        }
    }

    public readonly struct BandwidthTelemetryReport
    {
        public double ElapsedSeconds { get; }
        public long TotalBytesSent { get; }
        public long TotalPacketsSent { get; }
        public long TotalPacketsDropped { get; }
        public double KilobytesPerSecond { get; }
        public bool Meets80KbpsBudget => KilobytesPerSecond <= 80.0;

        public BandwidthTelemetryReport(double elapsedSeconds, long totalBytesSent, long totalPacketsSent, long totalPacketsDropped)
        {
            ElapsedSeconds = elapsedSeconds;
            TotalBytesSent = totalBytesSent;
            TotalPacketsSent = totalPacketsSent;
            TotalPacketsDropped = totalPacketsDropped;
            KilobytesPerSecond = elapsedSeconds > 0.0001 ? (totalBytesSent / 1024.0) / elapsedSeconds : 0.0;
        }
    }

    /// <summary>
    /// Deterministic loopback network pipe simulating RTT, jitter, and packet loss for S002 spikes (REQ-NET-001).
    /// </summary>
    public sealed class SimulatedNetworkChannel
    {
        private struct PendingPacket
        {
            public double DeliverAtSeconds;
            public byte[] Data;
            public int Length;
        }

        private readonly Queue<PendingPacket> _inFlight = new Queue<PendingPacket>();
        private readonly Random _rng;
        private double _clockSeconds;

        public float RttMs { get; set; }
        public float JitterMs { get; set; }
        public float PacketLossRate { get; set; }
        public long TotalBytesSent { get; private set; }
        public long TotalPacketsSent { get; private set; }
        public long TotalPacketsDropped { get; private set; }

        public SimulatedNetworkChannel(float rttMs = 100f, float jitterMs = 12f, float packetLossRate = 0.02f, int seed = 2026)
        {
            RttMs = rttMs;
            JitterMs = jitterMs;
            PacketLossRate = packetLossRate;
            _rng = new Random(seed);
        }

        public void SendUnreliable(byte[] payload, int length)
        {
            TotalPacketsSent++;
            TotalBytesSent += length;

            if (PacketLossRate > 0f && _rng.NextDouble() < PacketLossRate)
            {
                TotalPacketsDropped++;
                return;
            }

            double oneWayMs = (RttMs * 0.5) + (_rng.NextDouble() * JitterMs);
            byte[] copy = new byte[length];
            Buffer.BlockCopy(payload, 0, copy, 0, length);
            _inFlight.Enqueue(new PendingPacket
            {
                DeliverAtSeconds = _clockSeconds + (oneWayMs / 1000.0),
                Data = copy,
                Length = length
            });
        }

        public void AdvanceTime(double deltaSeconds)
        {
            if (deltaSeconds > 0.0) _clockSeconds += deltaSeconds;
        }

        public bool TryReceive(out byte[] data, out int length)
        {
            if (_inFlight.Count > 0 && _inFlight.Peek().DeliverAtSeconds <= _clockSeconds)
            {
                PendingPacket pkt = _inFlight.Dequeue();
                data = pkt.Data;
                length = pkt.Length;
                return true;
            }
            data = null;
            length = 0;
            return false;
        }

        public BandwidthTelemetryReport GetTelemetry()
        {
            return new BandwidthTelemetryReport(_clockSeconds, TotalBytesSent, TotalPacketsSent, TotalPacketsDropped);
        }
    }
}
