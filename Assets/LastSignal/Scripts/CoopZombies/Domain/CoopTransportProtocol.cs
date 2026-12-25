using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Zero-allocation little-endian binary frame codec for S020 transport heartbeats,
    /// reliable command envelopes, and escrow spend payloads.
    /// </summary>
    public static class CoopTransportFrameCodec
    {
        public const int MaxSnapshotFrameBytes = CoopSnapshotCodec.MaxSnapshotWithHealthBytes;
        public const int MaxReliableCommandBytes = 512;
        public const int HeartbeatFrameBytes = 17;
        public const int CommandHeaderBytes = 16;
        public const int FireCommandBodyBytes = 45;
        public const int HitConfirmBodyBytes = 44;
        public const int LimbSeverBodyBytes = 31;
        public const int EconomyRequestBodyBytes = 12;
        public const int EconomyReceiptBodyBytes = 32;
        public const int EconomyLedgerEntryBytes = 24;
        public const int EconomyLedgerSyncHeaderBytes = 8;
        public const int MaxEconomyLedgerSyncBodyBytes = EconomyLedgerSyncHeaderBytes + (CoopSnapshotCodec.MaxPlayers * EconomyLedgerEntryBytes);
        public const int ArcChainVfxHeaderBytes = 7;
        public const int ArcChainVfxMaxBodyBytes = ArcChainVfxHeaderBytes + (ArcDisruptorChainPacket.MaxEndpoints * 6);

        private const byte HeartbeatMagic0 = (byte)'L';
        private const byte HeartbeatMagic1 = (byte)'H';
        private const byte CommandMagic0 = (byte)'L';
        private const byte CommandMagic1 = (byte)'C';
        private const byte ProtocolVersion = 1;
        private const byte FlagIsFromHost = 1 << 0;
        private const byte FlagIsAck = 1 << 1;

        public static void EncodeHeartbeat(
            in CoopTransportHeartbeatFrame frame,
            Span<byte> destination,
            out int bytesWritten)
        {
            if (destination.Length < HeartbeatFrameBytes)
                throw new ArgumentException($"Destination must be at least {HeartbeatFrameBytes} bytes.", nameof(destination));

            destination[0] = HeartbeatMagic0;
            destination[1] = HeartbeatMagic1;
            destination[2] = ProtocolVersion;
            destination[3] = frame.SenderSlot;
            WriteUInt32(destination, 4, frame.Sequence);
            WriteInt32(destination, 8, frame.Tick);
            WriteInt32(destination, 12, BitConverter.SingleToInt32Bits(frame.ElapsedSeconds));

            byte flags = 0;
            if (frame.IsFromHost) flags |= FlagIsFromHost;
            if (frame.IsAck) flags |= FlagIsAck;
            destination[16] = flags;

            bytesWritten = HeartbeatFrameBytes;
        }

        public static bool TryDecodeHeartbeat(
            ReadOnlySpan<byte> source,
            out CoopTransportHeartbeatFrame frame)
        {
            frame = default;
            if (source.Length < HeartbeatFrameBytes)
                return false;

            if (source[0] != HeartbeatMagic0 || source[1] != HeartbeatMagic1 || source[2] != ProtocolVersion)
                return false;

            byte senderSlot = source[3];
            uint sequence = ReadUInt32(source, 4);
            int tick = ReadInt32(source, 8);
            float elapsedSeconds = BitConverter.Int32BitsToSingle(ReadInt32(source, 12));
            byte flags = source[16];

            frame = new CoopTransportHeartbeatFrame(
                senderSlot,
                sequence,
                tick,
                elapsedSeconds,
                (flags & FlagIsFromHost) != 0,
                (flags & FlagIsAck) != 0);
            return true;
        }

        public static void EncodeCommandEnvelope(
            CoopReliableCommandKind kind,
            byte playerSlot,
            long sequence,
            ReadOnlySpan<byte> body,
            Span<byte> destination,
            out int bytesWritten,
            byte flags = 0)
        {
            int maxBodyBytes = MaxReliableCommandBytes - CommandHeaderBytes;
            if (body.Length > maxBodyBytes)
                throw new ArgumentException($"Command body exceeds max {maxBodyBytes} bytes.", nameof(body));

            int totalBytes = CommandHeaderBytes + body.Length;
            if (destination.Length < totalBytes)
                throw new ArgumentException($"Destination must be at least {totalBytes} bytes.", nameof(destination));

            destination[0] = CommandMagic0;
            destination[1] = CommandMagic1;
            destination[2] = ProtocolVersion;
            destination[3] = (byte)kind;
            destination[4] = playerSlot;
            destination[5] = flags;
            WriteUInt16(destination, 6, (ushort)body.Length);
            WriteInt64(destination, 8, sequence);

            if (!body.IsEmpty)
                body.CopyTo(destination.Slice(CommandHeaderBytes));

            bytesWritten = totalBytes;
        }

        public static bool TryDecodeCommandEnvelope(
            ReadOnlySpan<byte> source,
            out CoopTransportCommandHeader header,
            out ReadOnlySpan<byte> body)
        {
            header = default;
            body = ReadOnlySpan<byte>.Empty;

            if (source.Length < CommandHeaderBytes)
                return false;

            if (source[0] != CommandMagic0 || source[1] != CommandMagic1 || source[2] != ProtocolVersion)
                return false;

            var kind = (CoopReliableCommandKind)source[3];
            byte playerSlot = source[4];
            byte flags = source[5];
            ushort payloadLength = ReadUInt16(source, 6);
            long sequence = ReadInt64(source, 8);

            int totalBytes = CommandHeaderBytes + payloadLength;
            if (totalBytes > MaxReliableCommandBytes || source.Length < totalBytes)
                return false;

            header = new CoopTransportCommandHeader(kind, playerSlot, flags, payloadLength, sequence);
            body = payloadLength > 0
                ? source.Slice(CommandHeaderBytes, payloadLength)
                : ReadOnlySpan<byte>.Empty;
            return true;
        }

        public static void EncodeEscrowSpendBody(int amountSp, Span<byte> destination, out int bytesWritten)
        {
            if (destination.Length < 4)
                throw new ArgumentException("Destination must be at least 4 bytes.", nameof(destination));

            WriteInt32(destination, 0, amountSp);
            bytesWritten = 4;
        }

        public static bool TryDecodeEscrowSpendBody(ReadOnlySpan<byte> body, out int amountSp)
        {
            if (body.Length < 4)
            {
                amountSp = 0;
                return false;
            }

            amountSp = ReadInt32(body, 0);
            return true;
        }

        public static void EncodeFireCommandBody(
            in FireCommandPacket packet,
            Span<byte> destination,
            out int bytesWritten)
        {
            if (destination.Length < FireCommandBodyBytes)
                throw new ArgumentException($"Destination must be at least {FireCommandBodyBytes} bytes.", nameof(destination));

            WriteInt32(destination, 0, packet.ShotId);
            destination[4] = packet.PlayerSlot;
            destination[5] = packet.WeaponIndex;
            destination[6] = (byte)packet.OverclockTier;
            destination[7] = (byte)packet.AmmoMod;
            destination[8] = packet.Flags;
            WriteInt32(destination, 9, packet.ClientTick);
            WriteVec3(destination, 13, packet.Origin);
            WriteVec3(destination, 25, packet.Direction);
            WriteSingle(destination, 37, packet.MaxRangeMeters);
            WriteSingle(destination, 41, packet.SubTickAlpha);
            bytesWritten = FireCommandBodyBytes;
        }

        public static bool TryDecodeFireCommandBody(
            ReadOnlySpan<byte> body,
            out FireCommandPacket packet)
        {
            packet = default;
            if (body.Length < FireCommandBodyBytes)
                return false;

            int shotId = ReadInt32(body, 0);
            byte playerSlot = body[4];
            byte weaponIndex = body[5];
            byte ocRaw = body[6];
            byte modRaw = body[7];
            byte flags = body[8];
            int clientTick = ReadInt32(body, 9);
            Vec3 origin = ReadVec3(body, 13);
            Vec3 direction = ReadVec3(body, 25);
            float maxRange = ReadSingle(body, 37);
            float subTickAlpha = ReadSingle(body, 41);

            if (!origin.IsFinite ||
                !direction.IsFinite ||
                float.IsNaN(maxRange) || float.IsInfinity(maxRange) || maxRange <= 0f ||
                float.IsNaN(subTickAlpha) || float.IsInfinity(subTickAlpha))
            {
                return false;
            }

            OverclockTier overclockTier = ocRaw <= (byte)OverclockTier.Tier3
                ? (OverclockTier)ocRaw
                : OverclockTier.Tier0;
            AmmoModType ammoMod = modRaw <= (byte)AmmoModType.ArmorShred
                ? (AmmoModType)modRaw
                : AmmoModType.None;

            packet = new FireCommandPacket(
                shotId,
                playerSlot,
                clientTick,
                origin,
                direction,
                weaponIndex,
                overclockTier,
                ammoMod,
                flags,
                maxRange,
                Math.Max(0f, Math.Min(1f, subTickAlpha)));
            return true;
        }

        public static void EncodeHitConfirmBody(
            in HitConfirmPacket packet,
            Span<byte> destination,
            out int bytesWritten)
        {
            if (destination.Length < HitConfirmBodyBytes)
                throw new ArgumentException($"Destination must be at least {HitConfirmBodyBytes} bytes.", nameof(destination));

            WriteInt32(destination, 0, packet.ShotId);
            WriteInt32(destination, 4, packet.TargetEntityId);
            WriteInt32(destination, 8, packet.SignalPointsDelta);
            WriteInt32(destination, 12, packet.RewoundServerTick);

            byte flags = 0;
            if (packet.Confirmed) flags |= 1 << 0;
            if (packet.IsHeadshot) flags |= 1 << 1;
            if (packet.Killed) flags |= 1 << 2;
            if (packet.Dismembered) flags |= 1 << 3;
            if (packet.HeadPopped) flags |= 1 << 4;
            if (packet.IsArmorDeflect) flags |= 1 << 5;
            if (packet.WasRewindClamped) flags |= 1 << 6;

            destination[16] = flags;
            destination[17] = (byte)packet.HitTier;
            destination[18] = (byte)packet.HitZone;
            destination[19] = (byte)(packet.DismemberMask & DismemberFlags.ValidMask);
            WriteVec3(destination, 20, packet.HitPoint);
            WriteVec3(destination, 32, packet.HitNormal);
            bytesWritten = HitConfirmBodyBytes;
        }

        public static bool TryDecodeHitConfirmBody(
            ReadOnlySpan<byte> body,
            out HitConfirmPacket packet)
        {
            packet = default;
            if (body.Length < HitConfirmBodyBytes)
                return false;

            int shotId = ReadInt32(body, 0);
            int targetEntityId = ReadInt32(body, 4);
            int spDelta = ReadInt32(body, 8);
            int rewoundTick = ReadInt32(body, 12);
            byte flags = body[16];
            byte tierRaw = body[17];
            byte zoneRaw = body[18];
            byte dismemberMask = (byte)(body[19] & DismemberFlags.ValidMask);
            Vec3 hitPoint = ReadVec3(body, 20);
            Vec3 hitNormal = ReadVec3(body, 32);

            if (!hitPoint.IsFinite || !hitNormal.IsFinite)
                return false;

            HitFeedbackTier hitTier = tierRaw <= (byte)HitFeedbackTier.KillOrDismember
                ? (HitFeedbackTier)tierRaw
                : HitFeedbackTier.None;
            HitZoneKind hitZone = zoneRaw <= (byte)HitZoneKind.ArmorVest
                ? (HitZoneKind)zoneRaw
                : HitZoneKind.Torso;

            packet = new HitConfirmPacket(
                shotId,
                targetEntityId,
                confirmed: (flags & (1 << 0)) != 0,
                isHeadshot: (flags & (1 << 1)) != 0,
                signalPointsDelta: spDelta,
                hitTier: hitTier,
                hitZone: hitZone,
                dismemberMask: dismemberMask,
                killed: (flags & (1 << 2)) != 0,
                dismembered: (flags & (1 << 3)) != 0,
                headPopped: (flags & (1 << 4)) != 0,
                isArmorDeflect: (flags & (1 << 5)) != 0,
                wasRewindClamped: (flags & (1 << 6)) != 0,
                hitPoint: hitPoint,
                hitNormal: hitNormal,
                rewoundServerTick: rewoundTick);
            return true;
        }

        public static void EncodeLimbSeverBody(
            in LimbSeverPacket packet,
            Span<byte> destination,
            out int bytesWritten)
        {
            if (destination.Length < LimbSeverBodyBytes)
                throw new ArgumentException($"Destination must be at least {LimbSeverBodyBytes} bytes.", nameof(destination));

            WriteInt32(destination, 0, packet.EntityId);
            destination[4] = (byte)(packet.NewDismemberMask & DismemberFlags.ValidMask);
            destination[5] = packet.ConvertedToCrawler ? (byte)1 : (byte)0;
            destination[6] = (byte)packet.HitZone;
            WriteVec3(destination, 7, packet.HitPoint);
            WriteVec3(destination, 19, packet.HitDirection);
            bytesWritten = LimbSeverBodyBytes;
        }

        public static bool TryDecodeLimbSeverBody(
            ReadOnlySpan<byte> body,
            out LimbSeverPacket packet)
        {
            packet = default;
            if (body.Length < LimbSeverBodyBytes)
                return false;

            int entityId = ReadInt32(body, 0);
            byte mask = (byte)(body[4] & DismemberFlags.ValidMask);
            bool convertedToCrawler = body[5] != 0;
            byte zoneRaw = body[6];
            Vec3 hitPoint = ReadVec3(body, 7);
            Vec3 hitDirection = ReadVec3(body, 19);

            if (!hitPoint.IsFinite || !hitDirection.IsFinite)
                return false;

            HitZoneKind hitZone = zoneRaw <= (byte)HitZoneKind.ArmorVest
                ? (HitZoneKind)zoneRaw
                : HitZoneKind.LeftLeg;

            packet = new LimbSeverPacket(entityId, mask, convertedToCrawler, hitZone, hitPoint, hitDirection);
            return true;
        }

        public static void EncodeEconomyRequestBody(
            byte actionType,
            int targetId,
            int auxParam,
            Span<byte> destination,
            out int bytesWritten,
            byte flags = 0)
        {
            if (destination.Length < EconomyRequestBodyBytes)
                throw new ArgumentException($"Destination must be at least {EconomyRequestBodyBytes} bytes.", nameof(destination));

            destination[0] = actionType;
            destination[1] = flags;
            WriteUInt16(destination, 2, 0);
            WriteInt32(destination, 4, targetId);
            WriteInt32(destination, 8, auxParam);
            bytesWritten = EconomyRequestBodyBytes;
        }

        public static bool TryDecodeEconomyRequestBody(
            ReadOnlySpan<byte> body,
            out byte actionType,
            out int targetId,
            out int auxParam,
            out byte flags)
        {
            if (body.Length < EconomyRequestBodyBytes)
            {
                actionType = 0;
                targetId = 0;
                auxParam = 0;
                flags = 0;
                return false;
            }

            actionType = body[0];
            flags = body[1];
            targetId = ReadInt32(body, 4);
            auxParam = ReadInt32(body, 8);
            return true;
        }

        public static void EncodeEconomyReceiptBody(
            in CoopEconomyTransactionReceipt receipt,
            Span<byte> destination,
            out int bytesWritten)
        {
            if (destination.Length < EconomyReceiptBodyBytes)
                throw new ArgumentException($"Destination must be at least {EconomyReceiptBodyBytes} bytes.", nameof(destination));

            destination[0] = receipt.PlayerSlot;
            destination[1] = receipt.ActionType;
            destination[2] = (byte)receipt.Status;
            destination[3] = 0;
            WriteInt32(destination, 4, receipt.TargetId);
            WriteInt32(destination, 8, receipt.SignalPointsDelta);
            WriteInt32(destination, 12, receipt.SalvageDelta);
            WriteInt32(destination, 16, receipt.ResultingSignalPoints);
            WriteInt32(destination, 20, receipt.ResultingSalvage);
            WriteInt32(destination, 24, receipt.AuxResultData);
            WriteUInt32(destination, 28, receipt.LedgerRevision);
            bytesWritten = EconomyReceiptBodyBytes;
        }

        public static bool TryDecodeEconomyReceiptBody(
            CommandId commandId,
            ReadOnlySpan<byte> body,
            out CoopEconomyTransactionReceipt receipt)
        {
            receipt = default;
            if (body.Length < EconomyReceiptBodyBytes)
                return false;

            byte playerSlot = body[0];
            byte actionType = body[1];
            byte statusRaw = body[2];
            int targetId = ReadInt32(body, 4);
            int spDelta = ReadInt32(body, 8);
            int salvageDelta = ReadInt32(body, 12);
            int resultingSp = ReadInt32(body, 16);
            int resultingSalvage = ReadInt32(body, 20);
            int auxResult = ReadInt32(body, 24);
            uint ledgerRevision = ReadUInt32(body, 28);

            TransactionStatus status = statusRaw <= (byte)TransactionStatus.TargetLocked
                ? (TransactionStatus)statusRaw
                : TransactionStatus.InvalidState;

            receipt = new CoopEconomyTransactionReceipt(
                commandId,
                actionType,
                targetId,
                playerSlot,
                status,
                spDelta,
                salvageDelta,
                resultingSp,
                resultingSalvage,
                auxResult,
                ledgerRevision);
            return true;
        }

        public static void EncodeEconomyLedgerSyncBody(
            bool powerGridOnline,
            uint ledgerRevision,
            ReadOnlySpan<CoopReplicatedPlayerLedger> entries,
            Span<byte> destination,
            out int bytesWritten)
        {
            int count = entries.Length > CoopSnapshotCodec.MaxPlayers ? CoopSnapshotCodec.MaxPlayers : entries.Length;
            int totalBytes = EconomyLedgerSyncHeaderBytes + (count * EconomyLedgerEntryBytes);
            if (destination.Length < totalBytes)
                throw new ArgumentException($"Destination must be at least {totalBytes} bytes.", nameof(destination));

            destination[0] = (byte)count;
            destination[1] = powerGridOnline ? (byte)1 : (byte)0;
            WriteUInt16(destination, 2, 0);
            WriteUInt32(destination, 4, ledgerRevision);

            int offset = EconomyLedgerSyncHeaderBytes;
            for (int i = 0; i < count; i++)
            {
                ref readonly CoopReplicatedPlayerLedger entry = ref entries[i];
                destination[offset + 0] = entry.PlayerSlot;
                destination[offset + 1] = entry.ActivePerksMask;
                destination[offset + 2] = entry.MaxPerkSlots;
                destination[offset + 3] = entry.WeaponOverclockTier;
                WriteInt32(destination, offset + 4, entry.SignalPoints);
                WriteInt32(destination, offset + 8, entry.Salvage);
                WriteUInt16(destination, offset + 12, entry.BarricadeSpEarnedThisWave);
                destination[offset + 14] = entry.WeaponAmmoMod;
                destination[offset + 15] = entry.NoiseDecoyCharges;
                destination[offset + 16] = entry.LethalTypeAndCharges;
                destination[offset + 17] = entry.SelfReviveChargesAndTotal;
                destination[offset + 18] = entry.StateFlags;
                destination[offset + 19] = 0;
                WriteUInt32(destination, offset + 20, entry.LedgerRevision);
                offset += EconomyLedgerEntryBytes;
            }

            bytesWritten = totalBytes;
        }

        public static bool TryDecodeEconomyLedgerSyncBody(
            ReadOnlySpan<byte> body,
            Span<CoopReplicatedPlayerLedger> entriesOut,
            out int entryCount,
            out bool powerGridOnline,
            out uint ledgerRevision)
        {
            entryCount = 0;
            powerGridOnline = false;
            ledgerRevision = 0u;

            if (body.Length < EconomyLedgerSyncHeaderBytes)
                return false;

            byte rawCount = body[0];
            if (rawCount > CoopSnapshotCodec.MaxPlayers || rawCount > entriesOut.Length)
                return false;

            int requiredBytes = EconomyLedgerSyncHeaderBytes + (rawCount * EconomyLedgerEntryBytes);
            if (body.Length < requiredBytes)
                return false;

            powerGridOnline = body[1] != 0;
            ledgerRevision = ReadUInt32(body, 4);

            int offset = EconomyLedgerSyncHeaderBytes;
            for (int i = 0; i < rawCount; i++)
            {
                byte slot = body[offset + 0];
                byte perksMask = body[offset + 1];
                byte maxPerkSlots = body[offset + 2];
                byte ocTier = body[offset + 3];
                int sp = ReadInt32(body, offset + 4);
                int salvage = ReadInt32(body, offset + 8);
                ushort barricadeSp = ReadUInt16(body, offset + 12);
                byte ammoMod = body[offset + 14];
                byte decoyCharges = body[offset + 15];
                byte lethalPacked = body[offset + 16];
                byte selfRevivePacked = body[offset + 17];
                byte stateFlags = body[offset + 18];
                uint entryRev = ReadUInt32(body, offset + 20);

                if (powerGridOnline)
                    stateFlags |= CoopReplicatedPlayerLedger.FlagPowerGridOnline;
                else
                    stateFlags &= unchecked((byte)~CoopReplicatedPlayerLedger.FlagPowerGridOnline);

                entriesOut[i] = new CoopReplicatedPlayerLedger(
                    slot,
                    sp,
                    salvage,
                    barricadeSp,
                    perksMask,
                    maxPerkSlots,
                    ocTier,
                    ammoMod,
                    decoyCharges,
                    lethalPacked,
                    selfRevivePacked,
                    stateFlags,
                    entryRev != 0u ? entryRev : ledgerRevision);

                offset += EconomyLedgerEntryBytes;
            }

            entryCount = rawCount;
            return true;
        }

        public static void EncodeArcChainVfxBody(
            in ArcDisruptorChainPacket packet,
            Span<byte> destination,
            out int bytesWritten)
        {
            byte count = packet.PointCount > ArcDisruptorChainPacket.MaxEndpoints
                ? (byte)ArcDisruptorChainPacket.MaxEndpoints
                : packet.PointCount;
            int requiredBytes = ArcChainVfxHeaderBytes + (count * 6);
            if (destination.Length < requiredBytes)
                throw new ArgumentException($"Destination must be at least {requiredBytes} bytes.", nameof(destination));

            destination[0] = packet.ShooterSlot;
            destination[1] = (byte)packet.OverclockTier;
            WriteUInt32(destination, 2, packet.ShotSeed);
            destination[6] = count;

            int offset = ArcChainVfxHeaderBytes;
            for (int i = 0; i < count; i++)
            {
                Vec3 pt = packet.GetPoint(i);
                WriteInt16(destination, offset + 0, CoopSnapshotCodec.QuantizeHorizontal(pt.X));
                WriteInt16(destination, offset + 2, CoopSnapshotCodec.QuantizeVertical(pt.Y));
                WriteInt16(destination, offset + 4, CoopSnapshotCodec.QuantizeHorizontal(pt.Z));
                offset += 6;
            }

            bytesWritten = requiredBytes;
        }

        public static bool TryDecodeArcChainVfxBody(
            ReadOnlySpan<byte> body,
            out ArcDisruptorChainPacket packet)
        {
            packet = default;
            if (body.Length < ArcChainVfxHeaderBytes + 12)
                return false;

            byte shooterSlot = body[0];
            byte rawTier = body[1];
            uint shotSeed = ReadUInt32(body, 2);
            byte count = body[6];
            if (count < 2 || count > ArcDisruptorChainPacket.MaxEndpoints)
                return false;

            int requiredBytes = ArcChainVfxHeaderBytes + (count * 6);
            if (body.Length < requiredBytes)
                return false;

            OverclockTier tier = rawTier <= (byte)OverclockTier.Tier3
                ? (OverclockTier)rawTier
                : OverclockTier.Tier0;

            Vec3 p0 = default, p1 = default, p2 = default, p3 = default, p4 = default, p5 = default, p6 = default;
            int offset = ArcChainVfxHeaderBytes;
            for (int i = 0; i < count; i++)
            {
                float x = CoopSnapshotCodec.DequantizeHorizontal(ReadInt16(body, offset + 0));
                float y = CoopSnapshotCodec.DequantizeVertical(ReadInt16(body, offset + 2));
                float z = CoopSnapshotCodec.DequantizeHorizontal(ReadInt16(body, offset + 4));
                var v = new Vec3(x, y, z);
                switch (i)
                {
                    case 0: p0 = v; break;
                    case 1: p1 = v; break;
                    case 2: p2 = v; break;
                    case 3: p3 = v; break;
                    case 4: p4 = v; break;
                    case 5: p5 = v; break;
                    case 6: p6 = v; break;
                }
                offset += 6;
            }

            packet = new ArcDisruptorChainPacket(
                shooterSlot,
                tier,
                shotSeed,
                count,
                p0, p1, p2, p3, p4, p5, p6);
            return true;
        }

        private static void WriteInt16(Span<byte> dst, int offset, short value)
        {
            dst[offset] = (byte)(value & 0xFF);
            dst[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private static short ReadInt16(ReadOnlySpan<byte> src, int offset)
        {
            return (short)(src[offset] | (src[offset + 1] << 8));
        }

        private static void WriteSingle(Span<byte> dst, int offset, float value)
        {
            WriteInt32(dst, offset, BitConverter.SingleToInt32Bits(value));
        }

        private static float ReadSingle(ReadOnlySpan<byte> src, int offset)
        {
            return BitConverter.Int32BitsToSingle(ReadInt32(src, offset));
        }

        private static void WriteVec3(Span<byte> dst, int offset, Vec3 v)
        {
            WriteSingle(dst, offset, v.X);
            WriteSingle(dst, offset + 4, v.Y);
            WriteSingle(dst, offset + 8, v.Z);
        }

        private static Vec3 ReadVec3(ReadOnlySpan<byte> src, int offset)
        {
            return new Vec3(
                ReadSingle(src, offset),
                ReadSingle(src, offset + 4),
                ReadSingle(src, offset + 8));
        }

        private static void WriteUInt16(Span<byte> dst, int offset, ushort value)
        {
            dst[offset] = (byte)(value & 0xFF);
            dst[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private static ushort ReadUInt16(ReadOnlySpan<byte> src, int offset)
        {
            return (ushort)(src[offset] | (src[offset + 1] << 8));
        }

        private static void WriteInt32(Span<byte> dst, int offset, int value)
        {
            dst[offset] = (byte)(value & 0xFF);
            dst[offset + 1] = (byte)((value >> 8) & 0xFF);
            dst[offset + 2] = (byte)((value >> 16) & 0xFF);
            dst[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static int ReadInt32(ReadOnlySpan<byte> src, int offset)
        {
            return src[offset]
                | (src[offset + 1] << 8)
                | (src[offset + 2] << 16)
                | (src[offset + 3] << 24);
        }

        private static void WriteUInt32(Span<byte> dst, int offset, uint value)
        {
            dst[offset] = (byte)(value & 0xFFU);
            dst[offset + 1] = (byte)((value >> 8) & 0xFFU);
            dst[offset + 2] = (byte)((value >> 16) & 0xFFU);
            dst[offset + 3] = (byte)((value >> 24) & 0xFFU);
        }

        private static uint ReadUInt32(ReadOnlySpan<byte> src, int offset)
        {
            return (uint)src[offset]
                | ((uint)src[offset + 1] << 8)
                | ((uint)src[offset + 2] << 16)
                | ((uint)src[offset + 3] << 24);
        }

        private static void WriteInt64(Span<byte> dst, int offset, long value)
        {
            dst[offset] = (byte)(value & 0xFFL);
            dst[offset + 1] = (byte)((value >> 8) & 0xFFL);
            dst[offset + 2] = (byte)((value >> 16) & 0xFFL);
            dst[offset + 3] = (byte)((value >> 24) & 0xFFL);
            dst[offset + 4] = (byte)((value >> 32) & 0xFFL);
            dst[offset + 5] = (byte)((value >> 40) & 0xFFL);
            dst[offset + 6] = (byte)((value >> 48) & 0xFFL);
            dst[offset + 7] = (byte)((value >> 56) & 0xFFL);
        }

        private static long ReadInt64(ReadOnlySpan<byte> src, int offset)
        {
            return (long)src[offset]
                | ((long)src[offset + 1] << 8)
                | ((long)src[offset + 2] << 16)
                | ((long)src[offset + 3] << 24)
                | ((long)src[offset + 4] << 32)
                | ((long)src[offset + 5] << 40)
                | ((long)src[offset + 6] << 48)
                | ((long)src[offset + 7] << 56);
        }
    }

    /// <summary>
    /// Pre-allocated fixed-capacity binary ring buffer for zero-GC transport queues.
    /// </summary>
    public sealed class CoopBinaryFrameRingBuffer
    {
        private readonly byte[][] _slots;
        private readonly int[] _lengths;
        private readonly ulong[] _senders;
        private int _head;
        private int _tail;
        private int _count;

        public int Count => _count;
        public int Capacity => _slots.Length;
        public int MaxFrameBytes { get; }
        public long DroppedCount { get; private set; }

        public CoopBinaryFrameRingBuffer(int capacity, int maxFrameBytes)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
            if (maxFrameBytes <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxFrameBytes), "MaxFrameBytes must be positive.");

            MaxFrameBytes = maxFrameBytes;
            _slots = new byte[capacity][];
            _lengths = new int[capacity];
            _senders = new ulong[capacity];
            for (int i = 0; i < capacity; i++)
            {
                _slots[i] = new byte[maxFrameBytes];
            }
        }

        public bool TryEnqueue(ulong senderClientId, ReadOnlySpan<byte> payload, bool dropOldestOnFull)
        {
            if (payload.Length > MaxFrameBytes)
            {
                DroppedCount++;
                return false;
            }

            if (_count == _slots.Length)
            {
                if (!dropOldestOnFull)
                {
                    DroppedCount++;
                    return false;
                }

                _head = (_head + 1) % _slots.Length;
                _count--;
                DroppedCount++;
            }

            if (payload.Length > 0)
                payload.CopyTo(_slots[_tail]);

            _lengths[_tail] = payload.Length;
            _senders[_tail] = senderClientId;
            _tail = (_tail + 1) % _slots.Length;
            _count++;
            return true;
        }

        public bool TryDequeue(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            if (_count == 0)
            {
                bytesRead = 0;
                senderClientId = 0UL;
                return false;
            }

            int length = _lengths[_head];
            if (destination.Length < length)
            {
                bytesRead = 0;
                senderClientId = 0UL;
                return false;
            }

            if (length > 0)
                _slots[_head].AsSpan(0, length).CopyTo(destination);

            bytesRead = length;
            senderClientId = _senders[_head];
            _head = (_head + 1) % _slots.Length;
            _count--;
            return true;
        }

        public bool TryDequeueRawRef(out byte[] buffer, out int length, out ulong senderClientId)
        {
            if (_count == 0)
            {
                buffer = null;
                length = 0;
                senderClientId = 0UL;
                return false;
            }

            buffer = _slots[_head];
            length = _lengths[_head];
            senderClientId = _senders[_head];
            _head = (_head + 1) % _slots.Length;
            _count--;
            return true;
        }

        public void Clear()
        {
            _head = 0;
            _tail = 0;
            _count = 0;
            Array.Clear(_lengths, 0, _lengths.Length);
            Array.Clear(_senders, 0, _senders.Length);
        }
    }

    /// <summary>
    /// Fixed 4-slot peer heartbeat and timeout tracker with zero steady-state heap allocations.
    /// </summary>
    public sealed class CoopPeerHeartbeatTracker
    {
        public const int MaxTrackedPeers = 4;

        private readonly bool[] _active = new bool[MaxTrackedPeers];
        private readonly ulong[] _clientIds = new ulong[MaxTrackedPeers];
        private readonly int[] _slots = new int[MaxTrackedPeers];
        private readonly double[] _lastSeenSeconds = new double[MaxTrackedPeers];
        private readonly uint[] _lastSequence = new uint[MaxTrackedPeers];
        private readonly int[] _heartbeatsReceived = new int[MaxTrackedPeers];
        private bool _hasSentHeartbeat;
        private double _lastSentSeconds;

        public float HeartbeatIntervalSeconds { get; private set; }
        public float HeartbeatTimeoutSeconds { get; private set; }

        public int ActivePeerCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxTrackedPeers; i++)
                {
                    if (_active[i]) count++;
                }
                return count;
            }
        }

        public CoopPeerHeartbeatTracker(float intervalSeconds = 0.5f, float timeoutSeconds = 3.0f)
        {
            Configure(intervalSeconds, timeoutSeconds);
        }

        public void Configure(float intervalSeconds, float timeoutSeconds)
        {
            HeartbeatIntervalSeconds = float.IsNaN(intervalSeconds) || intervalSeconds < 0.05f
                ? 0.05f
                : intervalSeconds;
            HeartbeatTimeoutSeconds = float.IsNaN(timeoutSeconds) || timeoutSeconds < 0.25f
                ? 0.25f
                : timeoutSeconds;
        }

        public bool RegisterPeer(ulong clientId, int slot, double nowSeconds)
        {
            if (clientId == 0UL)
                return false;

            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (_active[i] && _clientIds[i] == clientId)
                {
                    _slots[i] = slot;
                    _lastSeenSeconds[i] = nowSeconds;
                    return true;
                }
            }

            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (!_active[i])
                {
                    _active[i] = true;
                    _clientIds[i] = clientId;
                    _slots[i] = slot;
                    _lastSeenSeconds[i] = nowSeconds;
                    _lastSequence[i] = 0U;
                    _heartbeatsReceived[i] = 0;
                    return true;
                }
            }

            return false;
        }

        public bool UnregisterPeer(ulong clientId)
        {
            if (clientId == 0UL)
                return false;

            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (_active[i] && _clientIds[i] == clientId)
                {
                    _active[i] = false;
                    _clientIds[i] = 0UL;
                    _slots[i] = 0;
                    _lastSeenSeconds[i] = 0.0;
                    _lastSequence[i] = 0U;
                    _heartbeatsReceived[i] = 0;
                    return true;
                }
            }

            return false;
        }

        public bool RecordHeartbeat(ulong clientId, uint sequence, double nowSeconds)
        {
            if (clientId == 0UL)
                return false;

            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (_active[i] && _clientIds[i] == clientId)
                {
                    if (_heartbeatsReceived[i] == 0 || sequence > _lastSequence[i])
                        _lastSequence[i] = sequence;

                    if (nowSeconds > _lastSeenSeconds[i])
                        _lastSeenSeconds[i] = nowSeconds;

                    _heartbeatsReceived[i]++;
                    return true;
                }
            }

            return false;
        }

        public int CollectTimedOutPeers(double nowSeconds, Span<ulong> timedOutClientIdsOut)
        {
            int written = 0;
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (!_active[i])
                    continue;

                if ((nowSeconds - _lastSeenSeconds[i]) >= HeartbeatTimeoutSeconds)
                {
                    if (written < timedOutClientIdsOut.Length)
                    {
                        timedOutClientIdsOut[written] = _clientIds[i];
                        written++;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            return written;
        }

        public bool ShouldSendHeartbeat(double nowSeconds)
        {
            if (!_hasSentHeartbeat)
                return true;

            return (nowSeconds - _lastSentSeconds) >= HeartbeatIntervalSeconds;
        }

        public void MarkHeartbeatSent(double nowSeconds)
        {
            _hasSentHeartbeat = true;
            _lastSentSeconds = nowSeconds;
        }

        public int GetHeartbeatCount(ulong clientId)
        {
            if (clientId == 0UL)
                return 0;

            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (_active[i] && _clientIds[i] == clientId)
                    return _heartbeatsReceived[i];
            }

            return 0;
        }

        public bool TryGetSlot(ulong clientId, out int slot)
        {
            if (clientId != 0UL)
            {
                for (int i = 0; i < MaxTrackedPeers; i++)
                {
                    if (_active[i] && _clientIds[i] == clientId)
                    {
                        slot = _slots[i];
                        return true;
                    }
                }
            }

            slot = 0;
            return false;
        }

        public void Reset()
        {
            Array.Clear(_active, 0, MaxTrackedPeers);
            Array.Clear(_clientIds, 0, MaxTrackedPeers);
            Array.Clear(_slots, 0, MaxTrackedPeers);
            Array.Clear(_lastSeenSeconds, 0, MaxTrackedPeers);
            Array.Clear(_lastSequence, 0, MaxTrackedPeers);
            Array.Clear(_heartbeatsReceived, 0, MaxTrackedPeers);
            _hasSentHeartbeat = false;
            _lastSentSeconds = 0.0;
        }
    }

    /// <summary>
    /// Zero-allocation 64-sequence sliding-window command deduplication filter for player slots 1..4.
    /// </summary>
    public sealed class CoopCommandDeduplicationFilter
    {
        private const int MaxPlayerSlots = 4;

        private readonly bool[] _initialized = new bool[MaxPlayerSlots];
        private readonly long[] _highestSeq = new long[MaxPlayerSlots];
        private readonly ulong[] _seenMask = new ulong[MaxPlayerSlots];

        public bool TryAcceptCommand(CommandId commandId)
        {
            int slot = commandId.PlayerSlot;
            long seq = commandId.Sequence;
            if (slot < 1 || slot > MaxPlayerSlots || seq <= 0L)
                return false;

            int idx = slot - 1;
            if (!_initialized[idx])
            {
                _initialized[idx] = true;
                _highestSeq[idx] = seq;
                _seenMask[idx] = 1UL;
                return true;
            }

            if (seq > _highestSeq[idx])
            {
                long diff = seq - _highestSeq[idx];
                _seenMask[idx] = diff >= 64L
                    ? 1UL
                    : (_seenMask[idx] << (int)diff) | 1UL;
                _highestSeq[idx] = seq;
                return true;
            }

            long delta = _highestSeq[idx] - seq;
            if (delta >= 64L)
                return false;

            ulong bit = 1UL << (int)delta;
            if ((_seenMask[idx] & bit) != 0UL)
                return false;

            _seenMask[idx] |= bit;
            return true;
        }

        public void ResetSlot(int playerSlot)
        {
            if (playerSlot < 1 || playerSlot > MaxPlayerSlots)
                return;

            int idx = playerSlot - 1;
            _initialized[idx] = false;
            _highestSeq[idx] = 0L;
            _seenMask[idx] = 0UL;
        }

        public void ResetAll()
        {
            Array.Clear(_initialized, 0, MaxPlayerSlots);
            Array.Clear(_highestSeq, 0, MaxPlayerSlots);
            Array.Clear(_seenMask, 0, MaxPlayerSlots);
        }
    }

    /// <summary>
    /// Transport-agnostic parity session bridging <see cref="ICoopNetworkTransport"/>,
    /// <see cref="CoopEconomyEscrow"/>, and <see cref="WaveDirectorDomain"/>.
    /// </summary>
    public sealed class CoopTransportParitySession : IDisposable
    {
        private readonly ICoopNetworkTransport _transport;
        private readonly CoopEconomyEscrow _escrow;
        private readonly WaveDirectorDomain _waveDirector;
        private readonly CoopCommandDeduplicationFilter _dedupFilter = new CoopCommandDeduplicationFilter();
        private readonly CoopSnapshotSequenceFilter _snapshotFilter = new CoopSnapshotSequenceFilter();
        private readonly bool[] _connectedSlots = new bool[CoopSnapshotCodec.MaxPlayers];
        private readonly byte[] _snapshotTxBuffer = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
        private readonly byte[] _snapshotRxBuffer = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
        private readonly byte[] _commandTxBuffer = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
        private readonly byte[] _commandRxBuffer = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
        private readonly byte[] _escrowBodyBuffer = new byte[4];
        private readonly List<PlayerSnapshotState> _latestSnapshotPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
        private readonly List<ZombieReplicationState> _latestSnapshotZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
        private bool _disposed;

        public int ConnectedPeerCount { get; private set; }
        public CoopTransportPeerEvent LastDisconnectEvent { get; private set; }
        public int ProcessedCommandCount { get; private set; }
        public int DuplicateCommandsRejected { get; private set; }
        public int LastDecodedServerTick { get; private set; }
        public long RejectedOutOfOrderSnapshots => _snapshotFilter.RejectedOutOfOrderCount;
        public IReadOnlyList<PlayerSnapshotState> LatestSnapshotPlayers => _latestSnapshotPlayers;
        public IReadOnlyList<ZombieReplicationState> LatestSnapshotZombies => _latestSnapshotZombies;

        public CoopTransportParitySession(
            ICoopNetworkTransport transport,
            CoopEconomyEscrow escrow,
            WaveDirectorDomain waveDirector)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _escrow = escrow ?? throw new ArgumentNullException(nameof(escrow));
            _waveDirector = waveDirector ?? throw new ArgumentNullException(nameof(waveDirector));

            LastDisconnectEvent = new CoopTransportPeerEvent(0UL, 0, false, CoopDisconnectReason.None, string.Empty);

            if (_transport.IsConnected && _transport.LocalPlayerSlot >= 1 && _transport.LocalPlayerSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                int localSlot = _transport.LocalPlayerSlot;
                _connectedSlots[localSlot - 1] = true;

                var localId = new MatchPlayerId(localSlot);
                if (!_escrow.HasPlayer(localId))
                {
                    bool isSoloMatch = _transport.Mode == TransportMode.LocalLoopback && _transport.ConnectedPlayerCount <= 1;
                    _escrow.RegisterPlayer(localId, startingSp: 500, isSoloMatch: isSoloMatch);
                }
            }

            ConnectedPeerCount = Math.Max(CountConnectedSlots(), _transport.ConnectedPlayerCount);
            if (ConnectedPeerCount > _waveDirector.PlayerCount && ConnectedPeerCount <= CoopSnapshotCodec.MaxPlayers)
            {
                _waveDirector.OnPlayerConnected(ConnectedPeerCount);
            }

            _transport.PeerConnected += OnPeerConnected;
            _transport.PeerDisconnected += OnPeerDisconnected;
        }

        public void Tick(
            float deltaSeconds,
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies)
        {
            if (_disposed)
                return;

            if (_transport.IsHost && _transport.IsConnected)
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(
                    serverTick,
                    players,
                    zombies,
                    _snapshotTxBuffer,
                    out int bytesWritten);
                _transport.SendUnreliableSnapshot(new ReadOnlySpan<byte>(_snapshotTxBuffer, 0, bytesWritten));
            }

            _transport.Pump(deltaSeconds);
            ProcessIncomingFrames();
        }

        public bool SubmitEscrowSpend(byte playerSlot, long sequence, int amountSp)
        {
            if (_disposed || !_transport.IsConnected || playerSlot < 1 || playerSlot > CoopSnapshotCodec.MaxPlayers || sequence <= 0L || amountSp < 0)
                return false;

            CoopTransportFrameCodec.EncodeEscrowSpendBody(amountSp, _escrowBodyBuffer, out int bodyBytes);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.EscrowSpend,
                playerSlot,
                sequence,
                new ReadOnlySpan<byte>(_escrowBodyBuffer, 0, bodyBytes),
                _commandTxBuffer,
                out int totalBytes);

            _transport.SendReliableCommand(new ReadOnlySpan<byte>(_commandTxBuffer, 0, totalBytes));
            return true;
        }

        public void ProcessIncomingFrames()
        {
            if (_disposed)
                return;

            while (_transport.TryDequeueRawSnapshot(_snapshotRxBuffer, out int snapBytes, out ulong _))
            {
                if (_snapshotFilter.TryDecodeMonotonic(
                    new ReadOnlySpan<byte>(_snapshotRxBuffer, 0, snapBytes),
                    _latestSnapshotPlayers,
                    _latestSnapshotZombies,
                    out uint decodedTick) == CoopSnapshotDecodeStatus.Accepted)
                {
                    LastDecodedServerTick = unchecked((int)decodedTick);
                }
            }

            while (_transport.TryDequeueReliableCommand(_commandRxBuffer, out int cmdBytes, out ulong _))
            {
                var cmdSpan = new ReadOnlySpan<byte>(_commandRxBuffer, 0, cmdBytes);
                if (!CoopTransportFrameCodec.TryDecodeCommandEnvelope(
                    cmdSpan,
                    out CoopTransportCommandHeader header,
                    out ReadOnlySpan<byte> body))
                {
                    continue;
                }

                if (header.Kind != CoopReliableCommandKind.EscrowSpend)
                    continue;

                if (header.PlayerSlot < 1 || header.PlayerSlot > CoopSnapshotCodec.MaxPlayers || header.CommandSequence <= 0L)
                    continue;

                var commandId = new CommandId(header.PlayerSlot, header.CommandSequence);
                if (!_dedupFilter.TryAcceptCommand(commandId))
                {
                    DuplicateCommandsRejected++;
                    continue;
                }

                if (!CoopTransportFrameCodec.TryDecodeEscrowSpendBody(body, out int amountSp))
                    continue;

                var playerId = new MatchPlayerId(header.PlayerSlot);
                TransactionResult result = _escrow.SpendSignalPoints(commandId, playerId, amountSp);
                if (result.Status == TransactionStatus.DuplicateIgnored)
                {
                    DuplicateCommandsRejected++;
                }
                else if (result.Succeeded)
                {
                    ProcessedCommandCount++;
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _transport.PeerConnected -= OnPeerConnected;
            _transport.PeerDisconnected -= OnPeerDisconnected;
        }

        private void OnPeerConnected(CoopTransportPeerEvent evt)
        {
            int slot = evt.AssignedSlot;
            bool isNewSlot = false;
            if (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers)
            {
                isNewSlot = !_connectedSlots[slot - 1];
                _connectedSlots[slot - 1] = true;
            }

            int totalPlayers = Math.Max(CountConnectedSlots(), _transport.ConnectedPlayerCount);
            if (totalPlayers < 1) totalPlayers = 1;
            if (totalPlayers > CoopSnapshotCodec.MaxPlayers) totalPlayers = CoopSnapshotCodec.MaxPlayers;
            ConnectedPeerCount = totalPlayers;

            if ((!evt.IsLocalClient || isNewSlot) && slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers)
            {
                var playerId = new MatchPlayerId(slot);
                if (!_escrow.HasPlayer(playerId))
                {
                    bool isSoloMatch = _transport.Mode == TransportMode.LocalLoopback && _transport.ConnectedPlayerCount <= 1;
                    _escrow.RegisterPlayer(playerId, startingSp: 500, isSoloMatch: isSoloMatch);
                }

                _waveDirector.OnPlayerConnected(totalPlayers);
            }
        }

        private void OnPeerDisconnected(CoopTransportPeerEvent evt)
        {
            LastDisconnectEvent = evt;

            int slot = evt.AssignedSlot;
            if (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers)
            {
                _connectedSlots[slot - 1] = false;
            }

            int trackedCount = CountConnectedSlots();
            int remaining = trackedCount > 0 ? trackedCount : _transport.ConnectedPlayerCount;
            ConnectedPeerCount = remaining < 0 ? 0 : Math.Min(remaining, CoopSnapshotCodec.MaxPlayers);

            if (!evt.IsLocalClient && slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers)
            {
                var playerId = new MatchPlayerId(slot);
                _escrow.UnregisterPlayer(playerId);
                _dedupFilter.ResetSlot(slot);
            }

            _waveDirector.OnPlayerDisconnected(Math.Max(1, Math.Min(CoopSnapshotCodec.MaxPlayers, remaining)));
        }

        private int CountConnectedSlots()
        {
            int count = 0;
            for (int i = 0; i < _connectedSlots.Length; i++)
            {
                if (_connectedSlots[i]) count++;
            }
            return count;
        }
    }

    /// <summary>
    /// Deterministic Bucket C network condition simulator profile (RTT, jitter, packet loss).
    /// Pure C# 9.0, zero UnityEngine references.
    /// </summary>
    public readonly struct CoopNetworkSimulationProfile : IEquatable<CoopNetworkSimulationProfile>
    {
        public static CoopNetworkSimulationProfile Disabled =>
            new CoopNetworkSimulationProfile(false, 0f, 0f, 0f, 2026);

        public static CoopNetworkSimulationProfile BucketCStandard =>
            new CoopNetworkSimulationProfile(true, 130f, 12f, 0.02f, 2026);

        public static CoopNetworkSimulationProfile BucketCHighLatency =>
            new CoopNetworkSimulationProfile(true, 150f, 15f, 0.02f, 2026);

        public bool Enabled { get; }
        public float RttMs { get; }
        public float JitterMs { get; }
        public float PacketLossRate { get; }
        public int Seed { get; }

        public CoopNetworkSimulationProfile(
            bool enabled,
            float rttMs,
            float jitterMs,
            float packetLossRate,
            int seed = 2026)
        {
            Enabled = enabled;
            RttMs = ClampFinite(rttMs, 0f, 1000f);
            JitterMs = ClampFinite(jitterMs, 0f, 250f);
            PacketLossRate = ClampFinite(packetLossRate, 0f, 0.50f);
            Seed = seed == 0 ? 2026 : seed;
        }

        public CoopNetworkSimulationProfile WithSeed(int seed)
        {
            return new CoopNetworkSimulationProfile(Enabled, RttMs, JitterMs, PacketLossRate, seed);
        }

        public bool Equals(CoopNetworkSimulationProfile other)
        {
            return Enabled == other.Enabled
                && RttMs.Equals(other.RttMs)
                && JitterMs.Equals(other.JitterMs)
                && PacketLossRate.Equals(other.PacketLossRate)
                && Seed == other.Seed;
        }

        public override bool Equals(object obj) => obj is CoopNetworkSimulationProfile other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Enabled.GetHashCode();
                hash = (hash * 397) ^ RttMs.GetHashCode();
                hash = (hash * 397) ^ JitterMs.GetHashCode();
                hash = (hash * 397) ^ PacketLossRate.GetHashCode();
                hash = (hash * 397) ^ Seed;
                return hash;
            }
        }

        public static bool operator ==(CoopNetworkSimulationProfile left, CoopNetworkSimulationProfile right) => left.Equals(right);
        public static bool operator !=(CoopNetworkSimulationProfile left, CoopNetworkSimulationProfile right) => !left.Equals(right);

        private static float ClampFinite(float value, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return min;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    /// <summary>
    /// Zero-allocation pre-allocated packet delay/jitter/loss simulator queue for live NGO Bucket C validation.
    /// Supports unreliable channels (RTT/2 + jitter + loss) and reliable FIFO channels (RTT/2 + jitter, 0% drop, monotonic FIFO).
    /// </summary>
    public sealed class CoopNetworkConditionQueue
    {
        public const int DefaultCapacity = 128;
        public const int DefaultMaxFrameBytes = 600;

        private readonly byte[][] _slots;
        private readonly int[] _lengths;
        private readonly ulong[] _senders;
        private readonly double[] _deliverAt;
        private readonly bool[] _occupied;
        private readonly long[] _seqOrder;
        private readonly bool _isReliableChannel;
        private readonly int _maxFrameBytes;

        private CoopNetworkSimulationProfile _profile;
        private Random _rng;
        private int _pendingCount;
        private double _clockSeconds;
        private double _lastReliableDeliverAt;
        private long _nextSeq;

        public bool IsReliableChannel => _isReliableChannel;
        public CoopNetworkSimulationProfile Profile => _profile;
        public int Capacity => _slots.Length;
        public int MaxFrameBytes => _maxFrameBytes;
        public int PendingCount => _pendingCount;
        public double ClockSeconds => _clockSeconds;
        public long TotalPacketsSubmitted { get; private set; }
        public long TotalPacketsDelivered { get; private set; }
        public long TotalPacketsDropped { get; private set; }

        public double ObservedLossRate =>
            TotalPacketsSubmitted > 0L
                ? (double)TotalPacketsDropped / TotalPacketsSubmitted
                : 0.0;

        public CoopNetworkConditionQueue(
            bool isReliableChannel,
            int capacity = DefaultCapacity,
            int maxFrameBytes = DefaultMaxFrameBytes,
            CoopNetworkSimulationProfile? initialProfile = null)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), "Capacity must be positive.");
            if (maxFrameBytes <= 0)
                throw new ArgumentOutOfRangeException(nameof(maxFrameBytes), "MaxFrameBytes must be positive.");

            _isReliableChannel = isReliableChannel;
            _maxFrameBytes = maxFrameBytes;
            _slots = new byte[capacity][];
            _lengths = new int[capacity];
            _senders = new ulong[capacity];
            _deliverAt = new double[capacity];
            _occupied = new bool[capacity];
            _seqOrder = new long[capacity];

            for (int i = 0; i < capacity; i++)
                _slots[i] = new byte[maxFrameBytes];

            CoopNetworkSimulationProfile resolved = initialProfile ?? CoopNetworkSimulationProfile.Disabled;
            Configure(in resolved);
        }

        public void Configure(in CoopNetworkSimulationProfile profile)
        {
            _profile = profile;
            _rng = new Random(profile.Seed == 0 ? 2026 : profile.Seed);
            Reset();
        }

        public void AdvanceTime(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
                return;

            _clockSeconds += deltaSeconds;
        }

        public bool TryEnqueue(ulong senderClientId, ReadOnlySpan<byte> payload)
        {
            TotalPacketsSubmitted++;

            if (payload.Length < 0 || payload.Length > _maxFrameBytes)
            {
                TotalPacketsDropped++;
                return false;
            }

            if (!_isReliableChannel &&
                _profile.Enabled &&
                _profile.PacketLossRate > 0f &&
                _rng.NextDouble() < _profile.PacketLossRate)
            {
                TotalPacketsDropped++;
                return false;
            }

            int freeSlot = FindFreeSlot();
            if (freeSlot < 0)
            {
                if (_isReliableChannel)
                {
                    TotalPacketsDropped++;
                    return false;
                }

                int evictSlot = FindOldestOccupiedSlot();
                if (evictSlot < 0)
                {
                    TotalPacketsDropped++;
                    return false;
                }

                _occupied[evictSlot] = false;
                _lengths[evictSlot] = 0;
                _pendingCount--;
                TotalPacketsDropped++;
                freeSlot = evictSlot;
            }

            double oneWaySeconds = _profile.Enabled
                ? ((_profile.RttMs * 0.5) + (_rng.NextDouble() * _profile.JitterMs)) / 1000.0
                : 0.0;

            double deliverAt = _clockSeconds + oneWaySeconds;
            if (_isReliableChannel)
            {
                if (deliverAt < _lastReliableDeliverAt)
                    deliverAt = _lastReliableDeliverAt;
                _lastReliableDeliverAt = deliverAt;
            }

            if (payload.Length > 0)
                payload.CopyTo(_slots[freeSlot]);

            _lengths[freeSlot] = payload.Length;
            _senders[freeSlot] = senderClientId;
            _deliverAt[freeSlot] = deliverAt;
            _seqOrder[freeSlot] = ++_nextSeq;
            _occupied[freeSlot] = true;
            _pendingCount++;
            return true;
        }

        public bool TryDequeueReady(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            if (_pendingCount == 0)
            {
                bytesRead = 0;
                senderClientId = 0UL;
                return false;
            }

            int bestSlot = -1;
            double bestDeliverAt = double.MaxValue;
            long bestSeq = long.MaxValue;

            for (int i = 0; i < _occupied.Length; i++)
            {
                if (!_occupied[i])
                    continue;

                double deliverAt = _deliverAt[i];
                if (deliverAt > _clockSeconds)
                    continue;

                long seq = _seqOrder[i];
                if (bestSlot < 0 ||
                    deliverAt < bestDeliverAt ||
                    (deliverAt == bestDeliverAt && seq < bestSeq))
                {
                    bestSlot = i;
                    bestDeliverAt = deliverAt;
                    bestSeq = seq;
                }
            }

            if (bestSlot < 0)
            {
                bytesRead = 0;
                senderClientId = 0UL;
                return false;
            }

            int len = _lengths[bestSlot];
            if (destination.Length < len)
            {
                bytesRead = 0;
                senderClientId = 0UL;
                return false;
            }

            if (len > 0)
                _slots[bestSlot].AsSpan(0, len).CopyTo(destination);

            bytesRead = len;
            senderClientId = _senders[bestSlot];
            _occupied[bestSlot] = false;
            _lengths[bestSlot] = 0;
            _senders[bestSlot] = 0UL;
            _deliverAt[bestSlot] = 0.0;
            _seqOrder[bestSlot] = 0L;
            _pendingCount--;
            TotalPacketsDelivered++;
            return true;
        }

        public void Reset()
        {
            _pendingCount = 0;
            _clockSeconds = 0.0;
            _lastReliableDeliverAt = 0.0;
            _nextSeq = 0L;
            TotalPacketsSubmitted = 0L;
            TotalPacketsDelivered = 0L;
            TotalPacketsDropped = 0L;
            Array.Clear(_occupied, 0, _occupied.Length);
            Array.Clear(_lengths, 0, _lengths.Length);
            Array.Clear(_senders, 0, _senders.Length);
            Array.Clear(_deliverAt, 0, _deliverAt.Length);
            Array.Clear(_seqOrder, 0, _seqOrder.Length);
        }

        private int FindFreeSlot()
        {
            for (int i = 0; i < _occupied.Length; i++)
            {
                if (!_occupied[i])
                    return i;
            }
            return -1;
        }

        private int FindOldestOccupiedSlot()
        {
            int oldest = -1;
            long minSeq = long.MaxValue;
            for (int i = 0; i < _occupied.Length; i++)
            {
                if (_occupied[i] && _seqOrder[i] < minSeq)
                {
                    minSeq = _seqOrder[i];
                    oldest = i;
                }
            }
            return oldest;
        }
    }
}
