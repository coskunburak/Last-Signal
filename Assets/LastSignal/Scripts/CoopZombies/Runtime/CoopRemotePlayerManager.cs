using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S024 Manager coordinating up to 3 active <see cref="CoopRemotePlayerPresenter"/> puppets
    /// across player slots 1..4 (skipping the local player slot).
    /// Subscribes to <see cref="CoopSnapshotReceiver.SnapshotAccepted"/> and
    /// <see cref="CoopWeaponNetworkBridge.RemoteShotObserved"/>, maintains a slewed server clock
    /// estimate, and interpolates all remote puppets at 100ms buffer delay with zero steady-state GC.
    /// </summary>
    public sealed class CoopRemotePlayerManager : MonoBehaviour
    {
        private const double MaxClockSnapErrorSeconds = 0.50;
        private const double ClockDriftSlewFactor = 0.15;

        private readonly CoopRemotePlayerPresenter[] _presenters =
            new CoopRemotePlayerPresenter[CoopSnapshotCodec.MaxPlayers];

        private CoopSnapshotReceiver _snapshotReceiver;
        private CoopWeaponNetworkBridge _weaponBridge;
        private CoopPolygonThemeCatalog _themeCatalog;
        private CoopVfxPoolManager _vfxPoolManager;
        private BalanceCatalog _balanceCatalog;

        private bool _isSnapshotSubscribed;
        private bool _isWeaponBridgeSubscribed;
        private bool _hasServerTimeAnchor;
        private double _estimatedServerTime;

        public int LocalPlayerSlot { get; private set; } = 1;
        public double EstimatedServerTime => _estimatedServerTime;
        public bool HasServerTimeAnchor => _hasServerTimeAnchor;
        public uint LastProcessedSnapshotTick { get; private set; }
        public CoopSnapshotReceiver BoundSnapshotReceiver => _snapshotReceiver;
        public CoopWeaponNetworkBridge BoundWeaponBridge => _weaponBridge;

        public void Bind(
            CoopSnapshotReceiver receiver,
            CoopWeaponNetworkBridge weaponBridge,
            CoopPolygonThemeCatalog themeCatalog = null,
            CoopVfxPoolManager vfxPoolManager = null,
            BalanceCatalog balanceCatalog = null,
            int localPlayerSlot = 1)
        {
            if (!ReferenceEquals(_snapshotReceiver, receiver))
            {
                UnsubscribeSnapshotReceiver();
                _snapshotReceiver = receiver;
                _hasServerTimeAnchor = false;
                _estimatedServerTime = 0.0;
                LastProcessedSnapshotTick = 0u;
            }

            if (!ReferenceEquals(_weaponBridge, weaponBridge))
            {
                UnsubscribeWeaponBridge();
                _weaponBridge = weaponBridge;
            }

            _themeCatalog = themeCatalog;
            _vfxPoolManager = vfxPoolManager;
            _balanceCatalog = balanceCatalog ?? _balanceCatalog ?? BalanceCatalog.CreateDefaultV2();

            SetLocalPlayerSlot(localPlayerSlot);
            SubscribeEvents();
        }

        public void Unbind()
        {
            UnsubscribeSnapshotReceiver();
            UnsubscribeWeaponBridge();
            _snapshotReceiver = null;
            _weaponBridge = null;
            _hasServerTimeAnchor = false;
            _estimatedServerTime = 0.0;
            LastProcessedSnapshotTick = 0u;
        }

        public void SetLocalPlayerSlot(int localPlayerSlot)
        {
            int clamped = Mathf.Clamp(localPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            LocalPlayerSlot = clamped;
            if (_presenters[clamped - 1] != null)
                DespawnRemotePlayer(clamped);
        }

        public bool TryGetPresenter(int slot, out CoopRemotePlayerPresenter presenter)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
            {
                presenter = null;
                return false;
            }

            presenter = _presenters[slot - 1];
            return presenter != null;
        }

        public int GetActivePresenterCount()
        {
            int count = 0;
            for (int i = 0; i < _presenters.Length; i++)
            {
                if (_presenters[i] != null && _presenters[i].gameObject.activeSelf)
                    count++;
            }
            return count;
        }

        public void ForceInterpolateAll(double renderTime)
        {
            for (int i = 0; i < _presenters.Length; i++)
            {
                CoopRemotePlayerPresenter presenter = _presenters[i];
                if (presenter != null && presenter.gameObject.activeSelf)
                    presenter.Interpolate(renderTime);
            }
        }

        public void DespawnRemotePlayer(int slot)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            int idx = slot - 1;
            CoopRemotePlayerPresenter presenter = _presenters[idx];
            _presenters[idx] = null;

            if (presenter == null)
                return;

            if (Application.isPlaying)
                Destroy(presenter.gameObject);
            else
                DestroyImmediate(presenter.gameObject);
        }

        public void DespawnAll()
        {
            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                DespawnRemotePlayer(slot);

            _hasServerTimeAnchor = false;
            _estimatedServerTime = 0.0;
            LastProcessedSnapshotTick = 0u;
        }

        private void Update()
        {
            if (!_hasServerTimeAnchor)
                return;

            _estimatedServerTime += Time.deltaTime;
            for (int i = 0; i < _presenters.Length; i++)
            {
                CoopRemotePlayerPresenter presenter = _presenters[i];
                if (presenter != null && presenter.isActiveAndEnabled)
                    presenter.Interpolate(_estimatedServerTime);
            }
        }

        private void HandleSnapshotAccepted(
            uint serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies)
        {
            double snapshotTime = serverTick * CoopSnapshotCodec.FixedTickStepSecondsDouble;
            if (!_hasServerTimeAnchor)
            {
                _hasServerTimeAnchor = true;
                _estimatedServerTime = snapshotTime;
            }
            else
            {
                double error = snapshotTime - _estimatedServerTime;
                if (Math.Abs(error) > MaxClockSnapErrorSeconds)
                    _estimatedServerTime = snapshotTime;
                else if (Math.Abs(error) > 0.005)
                    _estimatedServerTime += error * ClockDriftSlewFactor;
            }

            LastProcessedSnapshotTick = serverTick;

            if (players == null)
                return;

            int count = players.Count;
            for (int i = 0; i < count; i++)
            {
                PlayerSnapshotState playerState = players[i];
                int slot = playerState.Slot;
                if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers || slot == LocalPlayerSlot)
                    continue;

                CoopRemotePlayerPresenter presenter = GetOrSpawnPresenter(slot);
                PlayerSnapshotEntry entry = playerState.ToEntry();
                presenter.PushSnapshot(serverTick, in entry);
            }
        }

        private void HandleRemoteShotObserved(in FireCommandPacket packet)
        {
            int slot = packet.PlayerSlot;
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers || slot == LocalPlayerSlot)
                return;

            if (!TryGetPresenter(slot, out CoopRemotePlayerPresenter presenter))
                return;

            WeaponId weaponId = CoopWeaponIndexMap.FromByte(packet.WeaponIndex);
            var dir = new Vector3(packet.Direction.X, packet.Direction.Y, packet.Direction.Z);
            presenter.TriggerRemoteMuzzleFlash(weaponId, packet.OverclockTier, dir);
        }

        private CoopRemotePlayerPresenter GetOrSpawnPresenter(int slot)
        {
            int idx = slot - 1;
            CoopRemotePlayerPresenter existing = _presenters[idx];
            if (existing != null)
                return existing;

            var go = new GameObject("RemotePlayer_P" + slot);
            CoopRemotePlayerPresenter presenter = go.AddComponent<CoopRemotePlayerPresenter>();
            bool useFemale = (slot % 2) == 0;
            presenter.Initialize((byte)slot, _themeCatalog, _vfxPoolManager, _balanceCatalog, useFemale);
            _presenters[idx] = presenter;
            return presenter;
        }

        private void SubscribeEvents()
        {
            if (_snapshotReceiver != null && !_isSnapshotSubscribed)
            {
                _snapshotReceiver.SnapshotAccepted += HandleSnapshotAccepted;
                _isSnapshotSubscribed = true;
            }

            if (_weaponBridge != null && !_isWeaponBridgeSubscribed)
            {
                _weaponBridge.RemoteShotObserved += HandleRemoteShotObserved;
                _isWeaponBridgeSubscribed = true;
            }
        }

        private void UnsubscribeSnapshotReceiver()
        {
            if (_snapshotReceiver != null && _isSnapshotSubscribed)
                _snapshotReceiver.SnapshotAccepted -= HandleSnapshotAccepted;
            _isSnapshotSubscribed = false;
        }

        private void UnsubscribeWeaponBridge()
        {
            if (_weaponBridge != null && _isWeaponBridgeSubscribed)
                _weaponBridge.RemoteShotObserved -= HandleRemoteShotObserved;
            _isWeaponBridgeSubscribed = false;
        }

        private void OnEnable()
        {
            SubscribeEvents();
        }

        private void OnDisable()
        {
            Unbind();
        }

        private void OnDestroy()
        {
            Unbind();
            DespawnAll();
        }
    }
}
