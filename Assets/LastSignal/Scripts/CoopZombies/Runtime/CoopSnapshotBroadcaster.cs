using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Host-side 30 Hz binary snapshot broadcaster (S021 WP-02 / WP-03 / WP-06).
    /// Encodes up to 4 players and 40 zombies into a pre-allocated 531-byte buffer
    /// with zero steady-state heap allocations and transmits via <see cref="ICoopNetworkTransport"/>.
    /// </summary>
    public sealed class CoopSnapshotBroadcaster : MonoBehaviour
    {
        public delegate void SnapshotStateCollector(
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut);

        public delegate bool RemoteHostStateProvider(int slot, out CoopRemotePlayerHostState state);

        private struct RemotePlayerSlotSource
        {
            public bool IsAssigned;
            public Transform Transform;
            public Func<byte> StanceProvider;
            public Func<byte> WeaponSlotProvider;
        }

        private readonly byte[] _txBuffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
        private readonly List<PlayerSnapshotState> _playersScratch = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
        private readonly List<ZombieReplicationState> _zombiesScratch = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
        private readonly RemotePlayerSlotSource[] _remotePlayerSlots = new RemotePlayerSlotSource[CoopSnapshotCodec.MaxPlayers];
        private readonly CoopBandwidthWindowMeter _bandwidthMeter = new CoopBandwidthWindowMeter();

        private ICoopNetworkTransport _transport;
        private CoopZombieMatchController _matchController;
        private SnapshotStateCollector _externalStateCollector;
        private Func<int, uint> _playerAckInputTickProvider;
        private RemoteHostStateProvider _remoteHostStateProvider;

        public ICoopNetworkTransport BoundTransport => _transport;
        public uint LastBroadcastTick { get; private set; }
        public int LastBytesWritten { get; private set; }
        public long TotalSnapshotsSent { get; private set; }
        public long TotalBytesSent { get; private set; }
        public CoopBandwidthWindowMeter BandwidthMeter => _bandwidthMeter;
        public ReadOnlySpan<byte> LastEncodedFrame =>
            LastBytesWritten > 0
                ? new ReadOnlySpan<byte>(_txBuffer, 0, LastBytesWritten)
                : ReadOnlySpan<byte>.Empty;

        public void Bind(ICoopNetworkTransport transport, CoopZombieMatchController matchController = null)
        {
            _transport = transport;
            _matchController = matchController;
        }

        public void Unbind()
        {
            _transport = null;
            _matchController = null;
        }

        public void SetExternalStateCollector(SnapshotStateCollector collector)
        {
            _externalStateCollector = collector;
        }

        public void SetPlayerAckInputTickProvider(Func<int, uint> provider)
        {
            _playerAckInputTickProvider = provider;
        }

        public void SetRemoteHostStateProvider(RemoteHostStateProvider provider)
        {
            _remoteHostStateProvider = provider;
        }

        public void RegisterRemotePlayer(
            int slot,
            Transform playerTransform,
            Func<byte> stanceProvider = null,
            Func<byte> weaponSlotProvider = null)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            int idx = slot - 1;
            _remotePlayerSlots[idx] = new RemotePlayerSlotSource
            {
                IsAssigned = playerTransform != null,
                Transform = playerTransform,
                StanceProvider = stanceProvider,
                WeaponSlotProvider = weaponSlotProvider
            };
        }

        public void UnregisterRemotePlayer(int slot)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            _remotePlayerSlots[slot - 1] = default;
        }

        public void ClearRemotePlayers()
        {
            Array.Clear(_remotePlayerSlots, 0, _remotePlayerSlots.Length);
        }

        public void TickBroadcast(uint serverTick)
        {
            if (_transport == null || !_transport.IsConnected || !_transport.IsHost)
                return;

            _playersScratch.Clear();
            _zombiesScratch.Clear();

            if (_externalStateCollector != null)
            {
                _externalStateCollector(_playersScratch, _zombiesScratch);
            }
            else if (_matchController != null)
            {
                GatherFromMatchController(_matchController, _playersScratch, _zombiesScratch);
            }

            TickBroadcast(serverTick, _playersScratch, _zombiesScratch);
        }

        public int TickBroadcast(
            uint serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies)
        {
            if (_transport == null || !_transport.IsConnected || !_transport.IsHost)
                return 0;

            using (CoopProfilerMarkers.SnapshotBroadcast.Auto())
            {
                int bytesWritten;
                using (CoopProfilerMarkers.SnapshotEncode.Auto())
                {
                    CoopSnapshotCodec.EncodeSnapshotWithHealth(
                        serverTick,
                        players,
                        zombies,
                        new Span<byte>(_txBuffer),
                        out bytesWritten);
                }

                _transport.SendUnreliableSnapshot(new ReadOnlySpan<byte>(_txBuffer, 0, bytesWritten));

                LastBroadcastTick = serverTick;
                LastBytesWritten = bytesWritten;
                TotalSnapshotsSent++;
                TotalBytesSent += bytesWritten;
                _bandwidthMeter.AdvanceTime(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                _bandwidthMeter.RecordPacket(bytesWritten);
                return bytesWritten;
            }
        }

        public BandwidthTelemetryReport GetBandwidthReport()
        {
            long dropped = _transport != null ? _transport.GetTelemetry().TotalPacketsDropped : 0L;
            return _bandwidthMeter.ToTelemetryReport(dropped);
        }

        public void ResetMetrics()
        {
            LastBroadcastTick = 0u;
            LastBytesWritten = 0;
            TotalSnapshotsSent = 0L;
            TotalBytesSent = 0L;
            _bandwidthMeter.Reset();
            Array.Clear(_txBuffer, 0, _txBuffer.Length);
        }

        private void GatherFromMatchController(
            CoopZombieMatchController matchController,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut)
        {
            CoopPlayerController localPlayer = matchController.LocalPlayer;
            CoopEconomyEscrow escrow = matchController.Escrow;

            if (localPlayer != null)
            {
                Transform tr = localPlayer.transform;
                Vector3 pos = tr.position;
                byte localSlot = (byte)Mathf.Clamp(matchController.LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers);
                WeaponSlotState activeSlot = localPlayer.Loadout != null ? localPlayer.Loadout.ActiveSlot : null;
                byte activeWeaponIndex = activeSlot != null
                    ? CoopWeaponIndexMap.ToByte(activeSlot.Spec.Id)
                    : (byte)0;

                bool isDowned = false;
                bool isDead = false;
                OverclockTier localOverclockTier = activeSlot != null ? activeSlot.OverclockTier : OverclockTier.Tier0;
                if (escrow != null && escrow.HasPlayer(matchController.LocalPlayerId))
                {
                    PlayerMatchLedger localLedger = escrow.GetPlayer(matchController.LocalPlayerId);
                    isDowned = localLedger.IsDowned;
                    isDead = localLedger.IsDead;
                    if (activeSlot == null)
                        localOverclockTier = localLedger.WeaponOverclockTier;
                }

                PlayerSnapshotStance localStance = isDead
                    ? PlayerSnapshotStance.Airborne
                    : (isDowned
                        ? PlayerSnapshotStance.Standing
                        : (!localPlayer.IsGrounded
                            ? PlayerSnapshotStance.Airborne
                            : (localPlayer.IsCrouching && !localPlayer.IsSprinting
                                ? PlayerSnapshotStance.Crouching
                                : (localPlayer.IsSprinting
                                    ? PlayerSnapshotStance.Sprinting
                                    : PlayerSnapshotStance.Standing))));

                PlayerSnapshotFlags localFlags = PlayerSnapshotFlags.None;
                if (isDowned || isDead) localFlags |= PlayerSnapshotFlags.Downed;
                if (localPlayer.IsBleeding && !isDead) localFlags |= PlayerSnapshotFlags.Bleeding;
                if (localPlayer.IsFlashlightOn && !isDead) localFlags |= PlayerSnapshotFlags.Flashlight;
                if (localPlayer.IsAiming && !isDowned && !isDead) localFlags |= PlayerSnapshotFlags.Ads;
                if (localPlayer.IsReloading && !isDowned && !isDead) localFlags |= PlayerSnapshotFlags.Reloading;

                uint localAckTick = _playerAckInputTickProvider != null ? _playerAckInputTickProvider(localSlot) : 0u;

                playersOut.Add(new PlayerSnapshotState(
                    localSlot,
                    pos.x,
                    pos.y,
                    pos.z,
                    tr.eulerAngles.y,
                    localPlayer.LookPitchDeg,
                    (byte)localStance,
                    activeWeaponIndex,
                    isDowned || isDead,
                    (byte)(localAckTick & 0xFFu),
                    localAckTick > 0u,
                    localOverclockTier,
                    localFlags));
            }

            int localPlayerSlot = matchController.LocalPlayerId.Slot;
            for (int i = 0; i < _remotePlayerSlots.Length && playersOut.Count < CoopSnapshotCodec.MaxPlayers; i++)
            {
                int slot = i + 1;
                if (slot == localPlayerSlot)
                    continue;

                if (_remoteHostStateProvider != null &&
                    _remoteHostStateProvider(slot, out CoopRemotePlayerHostState hostState))
                {
                    bool isDowned = (hostState.Flags & PlayerSnapshotFlags.Downed) != 0;
                    bool isDead = false;
                    OverclockTier ocTier = hostState.OverclockTier;
                    if (escrow != null)
                    {
                        var pid = new MatchPlayerId(slot);
                        if (escrow.HasPlayer(pid))
                        {
                            PlayerMatchLedger ledger = escrow.GetPlayer(pid);
                            isDowned |= ledger.IsDowned;
                            isDead = ledger.IsDead;
                            if ((int)ledger.WeaponOverclockTier > (int)ocTier)
                                ocTier = ledger.WeaponOverclockTier;
                        }
                    }

                    PlayerSnapshotStance stance = isDead ? PlayerSnapshotStance.Airborne : hostState.Stance;
                    PlayerSnapshotFlags flags = hostState.Flags;
                    if (isDowned || isDead)
                        flags |= PlayerSnapshotFlags.Downed;
                    if (isDead)
                        flags &= ~(PlayerSnapshotFlags.Bleeding | PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Ads | PlayerSnapshotFlags.Reloading);

                    uint remoteHostAckTick = hostState.LastProcessedInputTick > 0u
                        ? hostState.LastProcessedInputTick
                        : (_playerAckInputTickProvider != null ? _playerAckInputTickProvider(slot) : 0u);

                    playersOut.Add(new PlayerSnapshotState(
                        hostState.Slot,
                        hostState.Position.X,
                        hostState.Position.Y,
                        hostState.Position.Z,
                        hostState.YawDeg,
                        hostState.PitchDeg,
                        (byte)stance,
                        hostState.WeaponIndex,
                        isDowned || isDead,
                        (byte)(remoteHostAckTick & 0xFFu),
                        remoteHostAckTick > 0u,
                        ocTier,
                        flags));
                    continue;
                }

                ref readonly RemotePlayerSlotSource remote = ref _remotePlayerSlots[i];
                if (!remote.IsAssigned || remote.Transform == null)
                    continue;

                Vector3 pos = remote.Transform.position;
                byte fallbackStance = remote.StanceProvider != null ? (byte)(remote.StanceProvider() & 0x03) : (byte)0;
                byte weaponSlot = remote.WeaponSlotProvider != null ? (byte)(remote.WeaponSlotProvider() & 0x07) : (byte)0;
                bool fallbackDowned = false;
                bool fallbackDead = false;
                OverclockTier fallbackOcTier = OverclockTier.Tier0;
                if (escrow != null)
                {
                    var pid = new MatchPlayerId(slot);
                    if (escrow.HasPlayer(pid))
                    {
                        PlayerMatchLedger ledger = escrow.GetPlayer(pid);
                        fallbackDowned = ledger.IsDowned;
                        fallbackDead = ledger.IsDead;
                        fallbackOcTier = ledger.WeaponOverclockTier;
                    }
                }

                if (fallbackDead)
                {
                    fallbackStance = (byte)PlayerSnapshotStance.Airborne;
                    fallbackDowned = true;
                }

                uint remoteAckTick = _playerAckInputTickProvider != null ? _playerAckInputTickProvider(slot) : 0u;
                PlayerSnapshotFlags fallbackFlags = fallbackDowned ? PlayerSnapshotFlags.Downed : PlayerSnapshotFlags.None;

                playersOut.Add(new PlayerSnapshotState(
                    (byte)slot,
                    pos.x,
                    pos.y,
                    pos.z,
                    remote.Transform.eulerAngles.y,
                    0f,
                    fallbackStance,
                    weaponSlot,
                    fallbackDowned,
                    (byte)(remoteAckTick & 0xFFu),
                    remoteAckTick > 0u,
                    fallbackOcTier,
                    fallbackFlags));
            }

            IReadOnlyList<CoopZombieAgent> agents = matchController.ActiveAgents;
            if (agents == null)
                return;

            for (int i = 0; i < agents.Count && zombiesOut.Count < CoopSnapshotCodec.MaxZombies; i++)
            {
                CoopZombieAgent z = agents[i];
                if (z == null || z.IsDead)
                    continue;

                Vector3 zPos = z.transform.position;
                float maxHp = z.MaxHealth > 1f ? z.MaxHealth : 1f;
                byte hpByte = (byte)Mathf.Clamp(Mathf.RoundToInt((z.CurrentHealth / maxHp) * 255f), 0, 255);
                zombiesOut.Add(new ZombieReplicationState(
                    z.EntityId,
                    z.Archetype,
                    zPos.x,
                    zPos.y,
                    zPos.z,
                    z.transform.eulerAngles.y,
                    z.CurrentAnimState,
                    z.DismemberMask,
                    hpByte));
            }
        }

        private void OnDisable()
        {
            Unbind();
        }

        private void OnDestroy()
        {
            _externalStateCollector = null;
            _playerAckInputTickProvider = null;
            _remoteHostStateProvider = null;
            Unbind();
            ClearRemotePlayers();
        }
    }
}
