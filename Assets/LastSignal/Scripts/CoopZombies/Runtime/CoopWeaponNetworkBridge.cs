using System;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Transport-agnostic S023 reliable combat RPC bridge:
    /// Client -&gt; Host FireCommandPacket (ShotId, ClientTick, Origin, Dir, Weapon, Mods)
    /// Host -&gt; Shooter HitConfirmPacket (ShotId, HitTier, SpDelta)
    /// Host -&gt; Clients LimbSeverPacket (EntityId, NewDismemberMask, ConvertedToCrawler).
    /// Zero steady-state heap allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopWeaponNetworkBridge : MonoBehaviour
    {
        public const int PendingShotCapacity = 32;
        public const byte FlagServerBroadcast = 1 << 0;

        public delegate void RemoteShotObservedHandler(in FireCommandPacket packet);

        private struct PendingShotEntry
        {
            public bool Active;
            public int ShotId;
            public WeaponId WeaponId;
            public OverclockTier OverclockTier;
            public bool Confirmed;
        }

        private readonly byte[] _fireBodyBuffer = new byte[CoopTransportFrameCodec.FireCommandBodyBytes];
        private readonly byte[] _confirmBodyBuffer = new byte[CoopTransportFrameCodec.HitConfirmBodyBytes];
        private readonly byte[] _severBodyBuffer = new byte[CoopTransportFrameCodec.LimbSeverBodyBytes];
        private readonly byte[] _arcVfxBodyBuffer = new byte[CoopTransportFrameCodec.ArcChainVfxMaxBodyBytes];
        private readonly byte[] _txEnvelopeBuffer = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
        private readonly CoopCommandDeduplicationFilter _fireDedupFilter = new CoopCommandDeduplicationFilter();
        private readonly PendingShotEntry[] _pendingShots = new PendingShotEntry[PendingShotCapacity];
        private readonly int[] _recentSeverEntityIds = new int[8];
        private readonly byte[] _recentSeverMasks = new byte[8];
        private int _recentSeverCursor;
        private long _hostLimbSeverSequence = 1L;

        private ICoopNetworkTransport _transport;
        private CoopHostLagCompValidator _validator;
        private CoopZombieMatchController _matchController;
        private CoopPlayerController _localPlayer;
        private CoopHitmarkerPresenter _hitmarkerPresenter;
        private CoopChainArcVfx _chainArcVfx;
        private int _pendingCursor;
        private long _hostArcVfxSequence = 1L;

        public ICoopNetworkTransport BoundTransport => _transport;
        public CoopHostLagCompValidator Validator => _validator;
        public long FireCommandsSubmitted { get; private set; }
        public long FireCommandsValidatedOnHost { get; private set; }
        public long DuplicateFireCommandsRejected { get; private set; }
        public long SpoofedCommandsRejected { get; private set; }
        public long HitConfirmsSent { get; private set; }
        public long HitConfirmsReceived { get; private set; }
        public long LimbSeversSent { get; private set; }
        public long LimbSeversReceived { get; private set; }
        public long RemoteFireBroadcastsSent { get; private set; }
        public long RemoteFireBroadcastsReceived { get; private set; }
        public long ArcChainVfxBroadcastsSent { get; private set; }
        public long ArcChainVfxReceivedCount { get; private set; }
        public HitConfirmPacket LastHitConfirm { get; private set; }
        public LimbSeverPacket LastLimbSever { get; private set; }
        public ArcDisruptorChainPacket LastArcChainVfx { get; private set; }

        public event Action<HitConfirmPacket> HitConfirmReceived;
        public event Action<LimbSeverPacket> LimbSeverReceived;
        public event RemoteShotObservedHandler RemoteShotObserved;
        public event Action<ArcDisruptorChainPacket> ArcChainVfxReceived;

        public void Bind(
            ICoopNetworkTransport transport,
            CoopHostLagCompValidator validator,
            CoopZombieMatchController matchController = null,
            CoopPlayerController localPlayer = null,
            CoopHitmarkerPresenter hitmarkerPresenter = null)
        {
            _transport = transport;
            _validator = validator;
            _matchController = matchController;
            _localPlayer = localPlayer;
            _hitmarkerPresenter = hitmarkerPresenter;
        }

        public void SetLocalPlayer(CoopPlayerController localPlayer, CoopHitmarkerPresenter hitmarkerPresenter = null)
        {
            _localPlayer = localPlayer;
            if (hitmarkerPresenter != null)
                _hitmarkerPresenter = hitmarkerPresenter;
        }

        public void Unbind()
        {
            _transport = null;
        }

        public void OnPeerDisconnected(int playerSlot)
        {
            _fireDedupFilter.ResetSlot(playerSlot);
        }

        public void ResetSession()
        {
            _fireDedupFilter.ResetAll();
            Array.Clear(_pendingShots, 0, _pendingShots.Length);
            Array.Clear(_recentSeverEntityIds, 0, _recentSeverEntityIds.Length);
            Array.Clear(_recentSeverMasks, 0, _recentSeverMasks.Length);
            _recentSeverCursor = 0;
            _hostLimbSeverSequence = 1L;
            _hostArcVfxSequence = 1L;
            _pendingCursor = 0;
            FireCommandsSubmitted = 0L;
            FireCommandsValidatedOnHost = 0L;
            DuplicateFireCommandsRejected = 0L;
            SpoofedCommandsRejected = 0L;
            HitConfirmsSent = 0L;
            HitConfirmsReceived = 0L;
            LimbSeversSent = 0L;
            LimbSeversReceived = 0L;
            RemoteFireBroadcastsSent = 0L;
            RemoteFireBroadcastsReceived = 0L;
            ArcChainVfxBroadcastsSent = 0L;
            ArcChainVfxReceivedCount = 0L;
            LastHitConfirm = default;
            LastLimbSever = default;
            LastArcChainVfx = default;
        }

        public bool SubmitFireCommand(
            uint shotId,
            byte playerSlot,
            int clientTick,
            Vector3 eyeOrigin,
            Vector3 eyeDirection,
            WeaponId weaponId,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            bool isAiming,
            bool hasDeadEye,
            bool hasHollowPoint,
            float maxRangeMeters,
            float subTickAlpha = 0f)
        {
            if (_transport == null || !_transport.IsConnected)
                return false;

            int signedShotId = unchecked((int)(shotId == 0u ? 1u : shotId));
            long seq = shotId == 0u ? 1L : shotId;
            byte clampedSlot = (byte)Mathf.Clamp(playerSlot, 1, CoopSnapshotCodec.MaxPlayers);

            byte flags = 0;
            if (isAiming) flags |= FireCommandPacket.FlagAiming;
            if (hasDeadEye) flags |= FireCommandPacket.FlagDeadEye;
            if (hasHollowPoint) flags |= FireCommandPacket.FlagHollowPoint;

            var packet = new FireCommandPacket(
                signedShotId,
                clampedSlot,
                clientTick,
                new Vec3(eyeOrigin.x, eyeOrigin.y, eyeOrigin.z),
                new Vec3(eyeDirection.x, eyeDirection.y, eyeDirection.z),
                CoopWeaponIndexMap.ToByte(weaponId),
                overclockTier,
                ammoMod,
                flags,
                maxRangeMeters > 0f ? maxRangeMeters : 75f,
                subTickAlpha);

            return SubmitFireCommand(in packet, seq);
        }

        public void BroadcastHostShotVfx(
            uint shotId,
            byte hostSlot,
            int tick,
            Vector3 origin,
            Vector3 direction,
            WeaponId weaponId,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            bool isAiming,
            float maxRangeMeters)
        {
            if (_transport == null || !_transport.IsConnected || !_transport.IsHost)
                return;

            using (CoopProfilerMarkers.WeaponNetworkDispatch.Auto())
            {
                int signedShotId = unchecked((int)(shotId == 0u ? 1u : shotId));
                long seq = shotId == 0u ? 1L : shotId;
                byte clampedSlot = (byte)Mathf.Clamp(hostSlot, 1, CoopSnapshotCodec.MaxPlayers);
                byte flags = isAiming ? FireCommandPacket.FlagAiming : (byte)0;

                var packet = new FireCommandPacket(
                    signedShotId,
                    clampedSlot,
                    tick,
                    new Vec3(origin.x, origin.y, origin.z),
                    new Vec3(direction.x, direction.y, direction.z),
                    CoopWeaponIndexMap.ToByte(weaponId),
                    overclockTier,
                    ammoMod,
                    flags,
                    maxRangeMeters > 0f ? maxRangeMeters : 75f,
                    0f);

                BroadcastRemoteFireVfx(seq, in packet);
            }
        }

        public bool SubmitFireCommand(in FireCommandPacket packet, long commandSequence = 0L)
        {
            if (_transport == null || !_transport.IsConnected)
                return false;

            using (CoopProfilerMarkers.WeaponNetworkDispatch.Auto())
            {
                byte clampedSlot = (byte)Mathf.Clamp(packet.PlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
                long seq = commandSequence > 0L
                    ? commandSequence
                    : (packet.ShotId > 0 ? packet.ShotId : (long)(uint)packet.ShotId);
                if (seq <= 0L)
                    seq = 1L;

                RecordPendingShot(packet.ShotId, CoopWeaponIndexMap.FromByte(packet.WeaponIndex), packet.OverclockTier);

                CoopTransportFrameCodec.EncodeFireCommandBody(in packet, _fireBodyBuffer, out int bodyBytes);
                CoopTransportFrameCodec.EncodeCommandEnvelope(
                    CoopReliableCommandKind.Fire,
                    clampedSlot,
                    seq,
                    new ReadOnlySpan<byte>(_fireBodyBuffer, 0, bodyBytes),
                    _txEnvelopeBuffer,
                    out int totalBytes);

                _transport.SendReliableCommand(new ReadOnlySpan<byte>(_txEnvelopeBuffer, 0, totalBytes));
                FireCommandsSubmitted++;
                return true;
            }
        }

        public bool HandleInboundReliableCommand(
            ulong senderClientId,
            in CoopTransportCommandHeader header,
            ReadOnlySpan<byte> body)
        {
            switch (header.Kind)
            {
                case CoopReliableCommandKind.Fire:
                    HandleInboundFireCommand(senderClientId, in header, body);
                    return true;

                case CoopReliableCommandKind.HitConfirm:
                    HandleInboundHitConfirm(senderClientId, body);
                    return true;

                case CoopReliableCommandKind.LimbSever:
                    HandleInboundLimbSever(senderClientId, body);
                    return true;

                case CoopReliableCommandKind.ArcChainVfx:
                    HandleInboundArcChainVfx(senderClientId, body);
                    return true;

                default:
                    return false;
            }
        }

        private void HandleInboundFireCommand(
            ulong senderClientId,
            in CoopTransportCommandHeader header,
            ReadOnlySpan<byte> body)
        {
            if (_transport == null)
                return;

            if ((header.Flags & FlagServerBroadcast) != 0)
            {
                if (_transport.IsHost)
                    return;

                if (senderClientId != 0UL)
                {
                    SpoofedCommandsRejected++;
                    return;
                }

                if (!CoopTransportFrameCodec.TryDecodeFireCommandBody(body, out FireCommandPacket broadcastShot))
                    return;

                RemoteFireBroadcastsReceived++;
                RemoteShotObserved?.Invoke(in broadcastShot);
                return;
            }

            if (!_transport.IsHost || _validator == null)
                return;

            using (CoopProfilerMarkers.WeaponNetworkDispatch.Auto())
            {
                if (!TryAuthenticateSenderSlot(senderClientId, header.PlayerSlot, out int authSlot))
                {
                    SpoofedCommandsRejected++;
                    return;
                }

                long seq = header.CommandSequence > 0L ? header.CommandSequence : 1L;
                var cmdId = new CommandId(authSlot, seq);
                if (!_fireDedupFilter.TryAcceptCommand(cmdId))
                {
                    DuplicateFireCommandsRejected++;
                    return;
                }

                if (!CoopTransportFrameCodec.TryDecodeFireCommandBody(body, out FireCommandPacket decoded))
                    return;

                var authoritativeCmd = new FireCommandPacket(
                    decoded.ShotId,
                    (byte)authSlot,
                    decoded.ClientTick,
                    decoded.Origin,
                    decoded.Direction,
                    decoded.WeaponIndex,
                    decoded.OverclockTier,
                    decoded.AmmoMod,
                    decoded.Flags,
                    decoded.MaxRangeMeters,
                    decoded.SubTickAlpha);

                float clientRttMs = 0f;
                if (_transport is ICoopPeerRttProvider rttProvider &&
                    rttProvider.TryGetPeerRttMs(senderClientId, out float measuredRttMs))
                {
                    clientRttMs = measuredRttMs;
                }

                _validator.ValidateShot(
                    in authoritativeCmd,
                    clientRttMs,
                    out _,
                    out HitConfirmPacket confirmPacket,
                    out LimbSeverPacket severPacket,
                    out bool hasLimbSever);

                FireCommandsValidatedOnHost++;

                SendHitConfirmToShooter(senderClientId, (byte)authSlot, seq, in confirmPacket);

                if (hasLimbSever)
                    BroadcastLimbSever(seq, in severPacket);

                RemoteShotObserved?.Invoke(in authoritativeCmd);
                if (_transport.ConnectedPlayerCount > 1 || _transport is ICoopTargetedCommandTransport)
                    BroadcastRemoteFireVfx(seq, in authoritativeCmd);
            }
        }

        private void HandleInboundHitConfirm(ulong senderClientId, ReadOnlySpan<byte> body)
        {
            if (_transport != null && !_transport.IsHost && senderClientId != 0UL)
            {
                SpoofedCommandsRejected++;
                return;
            }

            if (!CoopTransportFrameCodec.TryDecodeHitConfirmBody(body, out HitConfirmPacket confirm))
                return;

            HitConfirmsReceived++;
            LastHitConfirm = confirm;

            OverclockTier matchedTier = OverclockTier.Tier0;
            for (int i = 0; i < _pendingShots.Length; i++)
            {
                if (_pendingShots[i].Active && _pendingShots[i].ShotId == confirm.ShotId)
                {
                    matchedTier = _pendingShots[i].OverclockTier;
                    _pendingShots[i].Confirmed = confirm.Confirmed;
                    break;
                }
            }

            if (confirm.Confirmed)
            {
                if (_localPlayer != null)
                {
                    _localPlayer.ApplyAuthoritativeHitConfirm(in confirm, matchedTier);
                }
                else if (_hitmarkerPresenter != null)
                {
                    _hitmarkerPresenter.NotifyHit(confirm.HitTier);
                    if (confirm.SignalPointsDelta > 0)
                        _hitmarkerPresenter.NotifySpAwarded(confirm.SignalPointsDelta, confirm.HitTier);
                }

                if (_matchController != null &&
                    _matchController.Escrow != null &&
                    _transport != null &&
                    !_transport.IsHost &&
                    confirm.SignalPointsDelta > 0 &&
                    (_matchController.EconomyNetworkAdapter == null || !_matchController.EconomyNetworkAdapter.HasReceivedAuthoritativeLedger))
                {
                    MatchPlayerId localId = _matchController.LocalPlayerId;
                    if (_matchController.Escrow.HasPlayer(localId))
                    {
                        var syncCmdId = new CommandId(localId.Slot, 900000000L + (long)(uint)confirm.ShotId);
                        _matchController.Escrow.RefundSignalPoints(syncCmdId, localId, confirm.SignalPointsDelta);
                    }
                }
            }

            HitConfirmReceived?.Invoke(confirm);
        }

        private void HandleInboundLimbSever(ulong senderClientId, ReadOnlySpan<byte> body)
        {
            if (_transport != null && !_transport.IsHost && senderClientId != 0UL)
            {
                SpoofedCommandsRejected++;
                return;
            }

            if (!CoopTransportFrameCodec.TryDecodeLimbSeverBody(body, out LimbSeverPacket sever))
                return;

            LimbSeversReceived++;
            LastLimbSever = sever;

            if (_matchController != null)
            {
                CoopZombieAgent target = _matchController.FindActiveAgentByEntityId(sever.EntityId);
                if (target != null && !target.IsDead)
                {
                    target.SyncDismemberState(sever.NewDismemberMask, sever.ConvertedToCrawler);
                }
            }

            LimbSeverReceived?.Invoke(sever);
        }

        private void SendHitConfirmToShooter(
            ulong targetClientId,
            byte playerSlot,
            long sequence,
            in HitConfirmPacket confirm)
        {
            CoopTransportFrameCodec.EncodeHitConfirmBody(in confirm, _confirmBodyBuffer, out int bodyBytes);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.HitConfirm,
                playerSlot,
                sequence,
                new ReadOnlySpan<byte>(_confirmBodyBuffer, 0, bodyBytes),
                _txEnvelopeBuffer,
                out int totalBytes);

            var span = new ReadOnlySpan<byte>(_txEnvelopeBuffer, 0, totalBytes);
            if (_transport is ICoopTargetedCommandTransport targeted)
                targeted.SendReliableCommandToClient(targetClientId, span);
            else
                _transport.SendReliableCommand(span);

            HitConfirmsSent++;
        }

        public void BroadcastHostLimbSever(
            int entityId,
            byte newDismemberMask,
            bool convertedToCrawler,
            HitZoneKind hitZone,
            Vector3 hitPoint,
            Vector3 hitDirection)
        {
            if (_transport == null || !_transport.IsConnected || !_transport.IsHost)
                return;

            byte sanitizedMask = (byte)(newDismemberMask & DismemberFlags.ValidMask);
            if (sanitizedMask == DismemberFlags.None || WasRecentLimbSeverBroadcast(entityId, sanitizedMask))
                return;

            var sever = new LimbSeverPacket(
                entityId,
                sanitizedMask,
                convertedToCrawler,
                hitZone,
                new Vec3(hitPoint.x, hitPoint.y, hitPoint.z),
                new Vec3(hitDirection.x, hitDirection.y, hitDirection.z));

            BroadcastLimbSever(_hostLimbSeverSequence++, in sever);
        }

        private bool WasRecentLimbSeverBroadcast(int entityId, byte mask)
        {
            for (int i = 0; i < _recentSeverEntityIds.Length; i++)
            {
                if (_recentSeverEntityIds[i] == entityId && _recentSeverMasks[i] == mask)
                    return true;
            }
            return false;
        }

        private void RecordRecentLimbSeverBroadcast(int entityId, byte mask)
        {
            _recentSeverEntityIds[_recentSeverCursor] = entityId;
            _recentSeverMasks[_recentSeverCursor] = mask;
            _recentSeverCursor = (_recentSeverCursor + 1) % _recentSeverEntityIds.Length;
        }

        private void BroadcastLimbSever(long sequence, in LimbSeverPacket sever)
        {
            RecordRecentLimbSeverBroadcast(sever.EntityId, sever.NewDismemberMask);
            CoopTransportFrameCodec.EncodeLimbSeverBody(in sever, _severBodyBuffer, out int bodyBytes);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.LimbSever,
                playerSlot: 1,
                sequence,
                new ReadOnlySpan<byte>(_severBodyBuffer, 0, bodyBytes),
                _txEnvelopeBuffer,
                out int totalBytes);

            var span = new ReadOnlySpan<byte>(_txEnvelopeBuffer, 0, totalBytes);
            if (_transport is ICoopTargetedCommandTransport targeted)
                targeted.BroadcastReliableCommandToClients(span);
            else
                _transport.SendReliableCommand(span);

            LimbSeversSent++;
        }

        private void BroadcastRemoteFireVfx(long sequence, in FireCommandPacket packet)
        {
            CoopTransportFrameCodec.EncodeFireCommandBody(in packet, _fireBodyBuffer, out int bodyBytes);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.Fire,
                packet.PlayerSlot,
                sequence,
                new ReadOnlySpan<byte>(_fireBodyBuffer, 0, bodyBytes),
                _txEnvelopeBuffer,
                out int totalBytes,
                flags: FlagServerBroadcast);

            var span = new ReadOnlySpan<byte>(_txEnvelopeBuffer, 0, totalBytes);
            if (_transport is ICoopTargetedCommandTransport targeted)
                targeted.BroadcastReliableCommandToClients(span);
            else
                _transport.SendReliableCommand(span);

            RemoteFireBroadcastsSent++;
        }

        public void BroadcastArcChainVfx(
            byte shooterSlot,
            OverclockTier overclockTier,
            uint shotSeed,
            Vector3[] endpoints,
            int endpointCount)
        {
            if (_transport == null || !_transport.IsConnected || !_transport.IsHost || endpoints == null || endpointCount < 2)
                return;

            int clampedCount = Mathf.Min(endpointCount, ArcDisruptorChainPacket.MaxEndpoints);
            Vec3 p0 = clampedCount > 0 ? new Vec3(endpoints[0].x, endpoints[0].y, endpoints[0].z) : default;
            Vec3 p1 = clampedCount > 1 ? new Vec3(endpoints[1].x, endpoints[1].y, endpoints[1].z) : default;
            Vec3 p2 = clampedCount > 2 ? new Vec3(endpoints[2].x, endpoints[2].y, endpoints[2].z) : default;
            Vec3 p3 = clampedCount > 3 ? new Vec3(endpoints[3].x, endpoints[3].y, endpoints[3].z) : default;
            Vec3 p4 = clampedCount > 4 ? new Vec3(endpoints[4].x, endpoints[4].y, endpoints[4].z) : default;
            Vec3 p5 = clampedCount > 5 ? new Vec3(endpoints[5].x, endpoints[5].y, endpoints[5].z) : default;
            Vec3 p6 = clampedCount > 6 ? new Vec3(endpoints[6].x, endpoints[6].y, endpoints[6].z) : default;

            var packet = new ArcDisruptorChainPacket(
                shooterSlot,
                overclockTier,
                shotSeed,
                (byte)clampedCount,
                p0, p1, p2, p3, p4, p5, p6);

            CoopTransportFrameCodec.EncodeArcChainVfxBody(in packet, _arcVfxBodyBuffer, out int bodyBytes);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.ArcChainVfx,
                shooterSlot,
                _hostArcVfxSequence++,
                new ReadOnlySpan<byte>(_arcVfxBodyBuffer, 0, bodyBytes),
                _txEnvelopeBuffer,
                out int totalBytes,
                flags: FlagServerBroadcast);

            var span = new ReadOnlySpan<byte>(_txEnvelopeBuffer, 0, totalBytes);
            if (_transport is ICoopTargetedCommandTransport targeted)
                targeted.BroadcastReliableCommandToClients(span);
            else
                _transport.SendReliableCommand(span);

            ArcChainVfxBroadcastsSent++;
        }

        private void HandleInboundArcChainVfx(ulong senderClientId, ReadOnlySpan<byte> body)
        {
            if (_transport != null && !_transport.IsHost && senderClientId != 0UL)
            {
                SpoofedCommandsRejected++;
                return;
            }

            if (_transport != null && _transport.IsHost)
                return;

            if (!CoopTransportFrameCodec.TryDecodeArcChainVfxBody(body, out ArcDisruptorChainPacket packet))
                return;

            ArcChainVfxReceivedCount++;
            LastArcChainVfx = packet;

            if (_chainArcVfx == null)
                _chainArcVfx = CoopChainArcVfx.Instance ?? (_matchController != null ? _matchController.GetComponent<CoopChainArcVfx>() : null);
            _chainArcVfx?.PlayPacket(in packet);

            ArcChainVfxReceived?.Invoke(packet);
        }

        private bool TryAuthenticateSenderSlot(ulong senderClientId, byte claimedSlot, out int authenticatedSlot)
        {
            if (_transport.Mode == TransportMode.LocalLoopback &&
                senderClientId == _transport.LocalClientId &&
                claimedSlot >= 1 &&
                claimedSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                authenticatedSlot = claimedSlot;
                return true;
            }

            if (_transport.TryGetAssignedSlot(senderClientId, out int mappedSlot) &&
                mappedSlot >= 1 &&
                mappedSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                authenticatedSlot = mappedSlot;
                return true;
            }

            if (senderClientId == _transport.LocalClientId)
            {
                authenticatedSlot = _transport.LocalPlayerSlot >= 1 && _transport.LocalPlayerSlot <= CoopSnapshotCodec.MaxPlayers
                    ? _transport.LocalPlayerSlot
                    : 1;
                return true;
            }

            authenticatedSlot = 0;
            return false;
        }

        private void RecordPendingShot(int shotId, WeaponId weaponId, OverclockTier overclockTier)
        {
            _pendingShots[_pendingCursor] = new PendingShotEntry
            {
                Active = true,
                ShotId = shotId,
                WeaponId = weaponId,
                OverclockTier = overclockTier,
                Confirmed = false
            };
            _pendingCursor = (_pendingCursor + 1) % _pendingShots.Length;
        }

        private void OnDisable()
        {
            Unbind();
        }

        private void OnDestroy()
        {
            Unbind();
            HitConfirmReceived = null;
            LimbSeverReceived = null;
            RemoteShotObserved = null;
            ArcChainVfxReceived = null;
            _chainArcVfx = null;
            _validator = null;
            _matchController = null;
            _localPlayer = null;
            _hitmarkerPresenter = null;
        }
    }
}
