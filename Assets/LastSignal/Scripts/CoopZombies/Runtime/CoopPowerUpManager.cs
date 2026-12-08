using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Host-authoritative Power-Up Manager (S018):
    /// - 8-slot zero-GC FIFO orb pool
    /// - Shuffle-bag pity pool &amp; wave drop cap
    /// - WP-04 out-of-bounds / exterior NavMesh drop suppression
    /// - Timed buffs (DoubleSignal 30s, InstaDismember 20s, PowerSurge 20s) + instant effects (MaxAmmo, Carpenter).
    /// </summary>
    public sealed class CoopPowerUpManager : MonoBehaviour
    {
        public const int OrbPoolCapacity = 8;

        private readonly CoopPowerUpPickup[] _orbPool = new CoopPowerUpPickup[OrbPoolCapacity];
        private NavMeshPath _interiorPath;
        private Action<PowerUpType> _cachedExpiredCallback;

        private CoopZombieMatchController _match;
        private CoopPolygonThemeCatalog _catalog;
        private int _poolCursor;
        private bool _initialized;

        public CoopPowerUpDropPool DropPool { get; private set; }
        public CoopActivePowerUpState ActiveState { get; private set; }
        public CoopZombieMatchController Match => _match;

        public bool IsDoubleSignalActive => ActiveState != null && ActiveState.IsActive(PowerUpType.DoubleSignal, CurrentTime);
        public bool IsInstaDismemberActive => ActiveState != null && ActiveState.IsActive(PowerUpType.InstaDismember, CurrentTime);
        public bool IsPowerSurgeActive => ActiveState != null && ActiveState.IsActive(PowerUpType.PowerSurge, CurrentTime);

        public int SuppressedOutOfBoundsDropCount { get; private set; }
        public int TotalOrbsSpawnedCount { get; private set; }
        public int TotalOrbsActivatedCount { get; private set; }
        public PowerUpType LastActivatedPowerUp { get; private set; }
        public bool HasActivatedAnyPowerUp { get; private set; }

        public int ActiveOrbCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < OrbPoolCapacity; i++)
                {
                    if (_orbPool[i] != null && _orbPool[i].IsActiveInPool)
                        count++;
                }
                return count;
            }
        }

        public event Action<PowerUpType, double> PowerUpActivated;
        public event Action<PowerUpType> PowerUpExpired;

        private double CurrentTime => Time.timeAsDouble;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Update()
        {
            if (ActiveState == null)
                return;

            ActiveState.Tick(CurrentTime, _cachedExpiredCallback);
        }

        private void OnDisable()
        {
            RecycleAllOrbs();
        }

        private void OnDestroy()
        {
            PowerUpActivated = null;
            PowerUpExpired = null;
            RecycleAllOrbs();
        }

        public void Initialize(CoopZombieMatchController match, CoopPolygonThemeCatalog catalog, int seed = 2026)
        {
            _match = match;
            _catalog = catalog;

            if (_interiorPath == null)
                _interiorPath = new NavMeshPath();
            if (_cachedExpiredCallback == null)
                _cachedExpiredCallback = HandleBuffExpired;

            if (DropPool == null)
                DropPool = new CoopPowerUpDropPool(seed);
            else
                DropPool.ResetAll(seed);

            if (ActiveState == null)
                ActiveState = new CoopActivePowerUpState();
            else
                ActiveState.ClearAll();

            EnsureOrbPool();
            RecycleAllOrbs();

            SuppressedOutOfBoundsDropCount = 0;
            TotalOrbsSpawnedCount = 0;
            TotalOrbsActivatedCount = 0;
            LastActivatedPowerUp = PowerUpType.MaxAmmo;
            HasActivatedAnyPowerUp = false;
            _initialized = true;
        }

        public float GetRemainingSeconds(PowerUpType type)
        {
            return ActiveState != null ? ActiveState.GetRemainingSeconds(type, CurrentTime) : 0f;
        }

        public bool IsHudBlinking(PowerUpType type)
        {
            return ActiveState != null && ActiveState.IsHudBlinking(type, CurrentTime);
        }

        public void ActivatePowerUp(PowerUpType type)
        {
            double duration = CoopActivePowerUpState.GetDefaultDurationSeconds(type);
            ActivatePowerUp(type, CurrentTime + duration);
        }

        public void ActivatePowerUp(PowerUpType type, double serverEndTime)
        {
            EnsureInitialized();

            double now = CurrentTime;
            TotalOrbsActivatedCount++;
            LastActivatedPowerUp = type;
            HasActivatedAnyPowerUp = true;

            switch (type)
            {
                case PowerUpType.MaxAmmo:
                    if (_match != null)
                    {
                        CoopPlayerController player = _match.LocalPlayer;
                        PlayerMatchLedger ledger = _match.GetLocalLedger();
                        if (player != null && (ledger == null || !ledger.IsDead))
                        {
                            player.Loadout?.GrantMaxAmmo();
                            player.OnMaxAmmoGranted();
                        }
                        _match.Escrow?.RefillLivingSquadEquipmentForMaxAmmo();
                        _match.SetBannerPublic("MAX AMMO!", 2.8f);
                    }
                    break;

                case PowerUpType.DoubleSignal:
                    ActiveState.Activate(PowerUpType.DoubleSignal, now, serverEndTime);
                    _match?.SetBannerPublic("DOUBLE SIGNAL (2X SP — 30s)", 2.8f);
                    break;

                case PowerUpType.InstaDismember:
                    ActiveState.Activate(PowerUpType.InstaDismember, now, serverEndTime);
                    _match?.SetBannerPublic("INSTA-DISMEMBER (20s)", 2.8f);
                    break;

                case PowerUpType.Carpenter:
                    if (_match != null)
                    {
                        _match.Escrow?.RepairAllBarricadesToMax();
                        _match.RepairAllArenaBarricadesVisuals();
                        _match.AwardPowerUpSp(BalanceCatalog.CarpenterRewardSp);
                        _match.SetBannerPublic("CARPENTER — BARRICADES REPAIRED +200 SP", 2.8f);
                    }
                    break;

                case PowerUpType.PowerSurge:
                    ActiveState.Activate(PowerUpType.PowerSurge, now, serverEndTime);
                    _match?.OnPowerSurgeActivated();
                    _match?.SetBannerPublic("POWER SURGE — FREE TRAPS & 2X STAMINA (20s)", 2.8f);
                    break;
            }

            PlayAnnouncerAudio(type);
            PowerUpActivated?.Invoke(type, serverEndTime);
        }

        public bool TryRollAndSpawnFromKill(CoopZombieAgent killedZombie, int currentWave, out PowerUpType spawnedType)
        {
            EnsureInitialized();
            spawnedType = default;

            if (killedZombie == null || DropPool == null)
                return false;

            bool hasEnteredArena = killedZombie.HasEnteredArena;
            if (!hasEnteredArena)
            {
                SuppressedOutOfBoundsDropCount++;
                return false;
            }

            if (!ValidateInteriorSpawnPosition(killedZombie.transform.position, hasEnteredArena: true, out Vector3 clampedPos))
            {
                SuppressedOutOfBoundsDropCount++;
                return false;
            }

            if (!DropPool.TryRollDrop(currentWave, out spawnedType))
                return false;

            SpawnOrbAtClampedPosition(clampedPos, spawnedType);
            return true;
        }

        public bool TrySpawnPowerUpAt(Vector3 worldPos, PowerUpType type, bool hasEnteredArena)
        {
            EnsureInitialized();

            if (!ValidateInteriorSpawnPosition(worldPos, hasEnteredArena, out Vector3 clampedPos))
            {
                SuppressedOutOfBoundsDropCount++;
                return false;
            }

            SpawnOrbAtClampedPosition(clampedPos, type);
            return true;
        }

        public void OnNewWave()
        {
            DropPool?.ResetWaveCounter();
        }

        public void ResetSession(int seed = 2026)
        {
            EnsureInitialized();
            DropPool.ResetAll(seed);
            ActiveState.ClearAll();
            RecycleAllOrbs();
            SuppressedOutOfBoundsDropCount = 0;
            TotalOrbsSpawnedCount = 0;
            TotalOrbsActivatedCount = 0;
            LastActivatedPowerUp = PowerUpType.MaxAmmo;
            HasActivatedAnyPowerUp = false;
        }

        public void RecycleAllOrbs()
        {
            for (int i = 0; i < OrbPoolCapacity; i++)
            {
                if (_orbPool[i] != null)
                    _orbPool[i].ForceRecycle();
            }
        }

        private bool ValidateInteriorSpawnPosition(Vector3 worldPos, bool hasEnteredArena, out Vector3 clampedPos)
        {
            clampedPos = worldPos;
            if (!hasEnteredArena)
                return false;

            bool hasValidInteriorNavMesh = NavMesh.SamplePosition(
                worldPos,
                out NavMeshHit hit,
                BalanceCatalog.PowerUpInteriorClampRadiusMeters,
                NavMesh.AllAreas);

            float clampDistance = hasValidInteriorNavMesh ? hit.distance : float.PositiveInfinity;
            Vector3 probePos = hasValidInteriorNavMesh ? hit.position : worldPos;

            bool isOnInteriorSideOfWindows = _match == null || _match.IsPositionOnInteriorSideOfBarricades(probePos);

            bool isReachableFromLivingPlayer = true;
            if (hasValidInteriorNavMesh && _match != null)
            {
                Vector3 reachabilityOrigin = Vector3.zero;
                bool hasReachabilityOrigin = false;

                if (_match.LocalPlayer != null)
                {
                    PlayerMatchLedger ledger = _match.GetLocalLedger();
                    bool playerAlive = ledger == null || (!ledger.IsDead && !ledger.IsDowned);
                    if (playerAlive && NavMesh.SamplePosition(_match.LocalPlayer.transform.position, out NavMeshHit playerHit, 3.0f, NavMesh.AllAreas))
                    {
                        reachabilityOrigin = playerHit.position;
                        hasReachabilityOrigin = true;
                    }
                }

                if (!hasReachabilityOrigin)
                {
                    if (NavMesh.SamplePosition(_match.InteriorNavMeshReferencePoint, out NavMeshHit refHit, 4.0f, NavMesh.AllAreas))
                    {
                        reachabilityOrigin = refHit.position;
                        hasReachabilityOrigin = true;
                    }
                    else if (_match.HasInteriorNavMeshReferencePoint)
                    {
                        isReachableFromLivingPlayer = false;
                    }
                }

                if (hasReachabilityOrigin)
                {
                    if (_interiorPath == null)
                        _interiorPath = new NavMeshPath();

                    isReachableFromLivingPlayer = NavMesh.CalculatePath(reachabilityOrigin, hit.position, NavMesh.AllAreas, _interiorPath)
                        && _interiorPath.status == NavMeshPathStatus.PathComplete;
                }
            }

            if (!PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(
                hasEnteredArena,
                hasValidInteriorNavMesh,
                clampDistance,
                isOnInteriorSideOfWindows,
                isReachableFromLivingPlayer))
            {
                return false;
            }

            clampedPos = hit.position;
            return true;
        }

        private void SpawnOrbAtClampedPosition(Vector3 navClampedPos, PowerUpType type)
        {
            CoopPowerUpPickup orb = AcquireOrbFromPool();
            Vector3 spawnPos = navClampedPos + Vector3.up * 0.65f;
            orb.Spawn(type, spawnPos, this, _catalog);
            TotalOrbsSpawnedCount++;
        }

        private CoopPowerUpPickup AcquireOrbFromPool()
        {
            EnsureOrbPool();

            for (int i = 0; i < OrbPoolCapacity; i++)
            {
                int idx = (_poolCursor + i) % OrbPoolCapacity;
                CoopPowerUpPickup candidate = _orbPool[idx];
                if (candidate != null && !candidate.gameObject.activeSelf)
                {
                    _poolCursor = (idx + 1) % OrbPoolCapacity;
                    return candidate;
                }
            }

            CoopPowerUpPickup recycled = _orbPool[_poolCursor];
            recycled.ForceRecycle();
            _poolCursor = (_poolCursor + 1) % OrbPoolCapacity;
            return recycled;
        }

        private void EnsureOrbPool()
        {
            for (int i = 0; i < OrbPoolCapacity; i++)
            {
                if (_orbPool[i] != null)
                    continue;

                var go = new GameObject($"PowerUpOrb_Pooled_{i}");
                go.transform.SetParent(transform, false);
                go.SetActive(false);
                _orbPool[i] = go.AddComponent<CoopPowerUpPickup>();
            }
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            if (_match == null)
                _match = CoopZombieMatchController.Instance ?? GetComponent<CoopZombieMatchController>();
            if (_catalog == null && _match != null)
                _catalog = _match.ThemeCatalog;

            Initialize(_match, _catalog, Environment.TickCount);
        }

        private void HandleBuffExpired(PowerUpType expiredType)
        {
            PowerUpExpired?.Invoke(expiredType);
        }

        private void PlayAnnouncerAudio(PowerUpType type)
        {
            if (_match == null)
                return;

            CoopPriorityAudioDirector audio = _match.PriorityAudio;
            if (audio == null)
                return;

            Vector3 pos = _match.LocalPlayer != null ? _match.LocalPlayer.transform.position : transform.position;
            audio.PlayPowerUpAnnouncer(type, pos);
        }
    }
}
