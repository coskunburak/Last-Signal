using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Host-authoritative per-player-slot zombie melee attack token cooldown state (S016).
    /// Prevents simultaneous multi-zombie frame bursts from one-shotting players while preserving
    /// independent threat slots for up to 4 co-op players. Zero UnityEngine dependencies; zero allocations.
    /// </summary>
    public sealed class ZombieAttackTokenState
    {
        public const int MaxPlayerSlots = 4;
        private const float TimeEpsilon = 1e-4f;

        private readonly float[] _lastAttackTimes = new float[MaxPlayerSlots];

        public float CooldownSeconds { get; }
        public int GrantedCount { get; private set; }
        public int DeniedCount { get; private set; }

        public ZombieAttackTokenState(float cooldownSeconds = BalanceCatalog.AttackTokenCooldownSeconds)
        {
            CooldownSeconds = float.IsNaN(cooldownSeconds) || float.IsInfinity(cooldownSeconds) || cooldownSeconds < 0f
                ? BalanceCatalog.AttackTokenCooldownSeconds
                : cooldownSeconds;
            Reset();
        }

        public bool TryAcquireAttackToken(int playerSlot, float currentTime)
        {
            if (playerSlot < 0 || playerSlot >= MaxPlayerSlots)
                return false;

            if (float.IsNaN(currentTime) || float.IsInfinity(currentTime))
            {
                DeniedCount++;
                return false;
            }

            float lastTime = _lastAttackTimes[playerSlot];
            if (!float.IsNegativeInfinity(lastTime))
            {
                // Clock reset/wrap grants immediately and re-anchors the slot timestamp.
                if (currentTime < lastTime)
                {
                    _lastAttackTimes[playerSlot] = currentTime;
                    GrantedCount++;
                    return true;
                }

                if ((currentTime - lastTime) + TimeEpsilon < CooldownSeconds)
                {
                    DeniedCount++;
                    return false;
                }
            }

            _lastAttackTimes[playerSlot] = currentTime;
            GrantedCount++;
            return true;
        }

        public bool TryAcquireAttackToken(MatchPlayerId playerId, float currentTime) =>
            TryAcquireAttackToken(playerId.Slot - 1, currentTime);

        public float GetCooldownRemaining(int playerSlot, float currentTime)
        {
            if (playerSlot < 0 || playerSlot >= MaxPlayerSlots || float.IsNaN(currentTime) || float.IsInfinity(currentTime))
                return 0f;

            float lastTime = _lastAttackTimes[playerSlot];
            if (float.IsNegativeInfinity(lastTime) || currentTime < lastTime)
                return 0f;

            float elapsed = currentTime - lastTime;
            if (elapsed + TimeEpsilon >= CooldownSeconds)
                return 0f;

            return Math.Max(0f, CooldownSeconds - elapsed);
        }

        public float GetCooldownRemaining(MatchPlayerId playerId, float currentTime) =>
            GetCooldownRemaining(playerId.Slot - 1, currentTime);

        public void Reset()
        {
            for (int i = 0; i < MaxPlayerSlots; i++)
                _lastAttackTimes[i] = float.NegativeInfinity;

            GrantedCount = 0;
            DeniedCount = 0;
        }

        public void ResetPlayer(int playerSlot)
        {
            if (playerSlot < 0 || playerSlot >= MaxPlayerSlots)
                return;

            _lastAttackTimes[playerSlot] = float.NegativeInfinity;
        }

        public void ResetPlayer(MatchPlayerId playerId) =>
            ResetPlayer(playerId.Slot - 1);
    }

    /// <summary>
    /// Evaluates whether a living zombie (standing or crawler) is stranded (>45m away or stuck >=12s
    /// with displacement <0.40m) and should be recycled back into the WaveDirector queue (S016).
    /// </summary>
    public static class StrandedZombieEvaluator
    {
        public static bool ShouldRequeue(
            float distanceToNearestLivingPlayer,
            float displacementMeters,
            float stuckElapsedSeconds,
            bool isAlive,
            bool isCrawler,
            float strandedDistanceMeters = BalanceCatalog.StrandedDistanceMeters,
            float strandedStuckSeconds = BalanceCatalog.StrandedStuckSeconds,
            float minDisplacementMeters = BalanceCatalog.StrandedMinDisplacementMeters)
        {
            if (!isAlive)
                return false;

            if (!float.IsNaN(distanceToNearestLivingPlayer) &&
                !float.IsInfinity(distanceToNearestLivingPlayer) &&
                distanceToNearestLivingPlayer > strandedDistanceMeters)
            {
                return true;
            }

            if (!float.IsNaN(stuckElapsedSeconds) &&
                !float.IsInfinity(stuckElapsedSeconds) &&
                !float.IsNaN(displacementMeters) &&
                !float.IsInfinity(displacementMeters) &&
                displacementMeters >= 0f &&
                stuckElapsedSeconds >= strandedStuckSeconds &&
                displacementMeters < minDisplacementMeters)
            {
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Normalized view frustum snapshot for spawn node visibility filtering (S016).
    /// </summary>
    public readonly struct PlayerViewFrustum
    {
        public Vec3 Position { get; }
        public Vec3 Forward { get; }
        public float HalfConeCosine { get; }

        public PlayerViewFrustum(Vec3 position, Vec3 forward, float coneDegrees = 70.0f)
        {
            Position = position;

            float fx = forward.X;
            float fy = forward.Y;
            float fz = forward.Z;
            bool badForward = float.IsNaN(fx) || float.IsInfinity(fx) ||
                              float.IsNaN(fy) || float.IsInfinity(fy) ||
                              float.IsNaN(fz) || float.IsInfinity(fz);
            if (badForward)
            {
                Forward = new Vec3(0f, 0f, 1f);
            }
            else
            {
                float lenSq = fx * fx + fy * fy + fz * fz;
                if (lenSq > 1e-8f)
                {
                    float invLen = 1.0f / (float)Math.Sqrt(lenSq);
                    Forward = new Vec3(fx * invLen, fy * invLen, fz * invLen);
                }
                else
                {
                    Forward = new Vec3(0f, 0f, 1f);
                }
            }

            float safeCone = float.IsNaN(coneDegrees) || float.IsInfinity(coneDegrees)
                ? BalanceCatalog.SpawnFrustumHalfAngleDegrees * 2.0f
                : Math.Max(1.0f, Math.Min(179.0f, coneDegrees));
            double halfAngleRadians = (safeCone * 0.5) * (Math.PI / 180.0);
            HalfConeCosine = (float)Math.Cos(halfAngleRadians);
        }
    }

    /// <summary>
    /// Pre-indexed spawn node descriptor for zero-allocation spawn candidate selection (S016).
    /// </summary>
    public readonly struct SpawnNodeCandidate
    {
        public int NodeIndex { get; }
        public int ZoneBitMask { get; }
        public Vec3 Position { get; }

        public SpawnNodeCandidate(int nodeIndex, int zoneBitMask, Vec3 position)
        {
            NodeIndex = nodeIndex;
            ZoneBitMask = zoneBitMask;
            Position = position;
        }
    }

    /// <summary>
    /// Fair-spawn visibility, minimum distance, and zone unlock bitmask evaluators (S016).
    /// </summary>
    public static class SpawnNodeFilterDomain
    {
        public static bool IsWithinMinDistance(
            Vec3 nodePos,
            Vec3 playerPos,
            float minDistanceMeters = BalanceCatalog.DefaultSpawnMinDistanceMeters)
        {
            if (float.IsNaN(minDistanceMeters) || float.IsInfinity(minDistanceMeters) || minDistanceMeters <= 0f)
                return false;

            Vec3 delta = nodePos - playerPos;
            float distSq = delta.LengthSq;
            if (float.IsNaN(distSq) || float.IsInfinity(distSq))
                return false;

            return distSq <= minDistanceMeters * minDistanceMeters;
        }

        public static bool IsInsideForwardFrustum(
            Vec3 nodePos,
            in PlayerViewFrustum player,
            float frustumRangeMeters = BalanceCatalog.DefaultSpawnFrustumGuardRangeMeters)
        {
            if (player.Forward.LengthSq <= 1e-8f)
                return false;

            if (float.IsNaN(frustumRangeMeters) || float.IsInfinity(frustumRangeMeters) || frustumRangeMeters <= 0f)
                return false;

            Vec3 delta = nodePos - player.Position;
            float distSq = delta.LengthSq;
            if (float.IsNaN(distSq) || float.IsInfinity(distSq))
                return false;

            if (distSq > frustumRangeMeters * frustumRangeMeters)
                return false;

            if (distSq <= 1e-6f)
                return true;

            float invDist = 1.0f / (float)Math.Sqrt(distSq);
            Vec3 dir = new Vec3(delta.X * invDist, delta.Y * invDist, delta.Z * invDist);
            return Vec3.Dot(player.Forward, dir) >= player.HalfConeCosine;
        }

        public static bool IsBlockedByPlayer(
            Vec3 nodePos,
            in PlayerViewFrustum player,
            bool hasUnobstructedLos,
            float minDistanceMeters = BalanceCatalog.DefaultSpawnMinDistanceMeters,
            float frustumRangeMeters = BalanceCatalog.DefaultSpawnFrustumGuardRangeMeters)
        {
            if (IsWithinMinDistance(nodePos, player.Position, minDistanceMeters))
                return true;

            return hasUnobstructedLos && IsInsideForwardFrustum(nodePos, in player, frustumRangeMeters);
        }

        public static bool IsBlockedByAnyPlayer(
            Vec3 nodePosition,
            ReadOnlySpan<PlayerViewFrustum> players,
            ReadOnlySpan<bool> hasUnobstructedLosPerPlayer,
            float minDistanceMeters = BalanceCatalog.DefaultSpawnMinDistanceMeters,
            float frustumRangeMeters = BalanceCatalog.DefaultSpawnFrustumGuardRangeMeters)
        {
            if (players.Length == 0)
                return false;

            for (int i = 0; i < players.Length; i++)
            {
                bool hasLos = i < hasUnobstructedLosPerPlayer.Length && hasUnobstructedLosPerPlayer[i];
                if (IsBlockedByPlayer(nodePosition, in players[i], hasLos, minDistanceMeters, frustumRangeMeters))
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Zero-allocation candidate selector scanning <paramref name="candidates"/> in circular order
        /// from <paramref name="startOffset"/>.
        /// <para>
        /// Semantics of <paramref name="candidateBlockedByLos"/>: <c>candidateBlockedByLos[i]</c>
        /// indicates whether at least one player has unobstructed line-of-sight to candidate <c>i</c>
        /// (passed as <c>hasUnobstructedLos</c> into <see cref="IsBlockedByPlayer"/> so candidates
        /// inside a player's forward frustum are blocked only when LOS is unobstructed, while
        /// candidates within min-distance are always blocked). Empty <paramref name="candidateBlockedByLos"/>
        /// treats LOS as occluded (min-distance guard still applies).
        /// </para>
        /// </summary>
        public static int SelectFirstValidCandidateIndex(
            int unlockedZonesMask,
            ReadOnlySpan<SpawnNodeCandidate> candidates,
            ReadOnlySpan<PlayerViewFrustum> players,
            ReadOnlySpan<bool> candidateBlockedByLos,
            int startOffset = 0)
        {
            int count = candidates.Length;
            if (count == 0)
                return -1;

            int start = ((startOffset % count) + count) % count;

            for (int i = 0; i < count; i++)
            {
                int idx = (start + i) % count;
                ref readonly SpawnNodeCandidate candidate = ref candidates[idx];
                if (!IsZoneMaskUnlocked(unlockedZonesMask, candidate.ZoneBitMask))
                    continue;

                bool hasUnobstructedLos = idx < candidateBlockedByLos.Length && candidateBlockedByLos[idx];
                bool blocked = false;
                for (int p = 0; p < players.Length; p++)
                {
                    if (IsBlockedByPlayer(candidate.Position, in players[p], hasUnobstructedLos))
                    {
                        blocked = true;
                        break;
                    }
                }

                if (!blocked)
                    return idx;
            }

            return -1;
        }

        public static int GetZoneBitIndex(ZoneId zoneId)
        {
            string val = zoneId.Value;
            if (string.IsNullOrEmpty(val))
                return -1;

            if (string.Equals(val, "courtyard", StringComparison.OrdinalIgnoreCase))
                return 0;
            if (string.Equals(val, "north_yard", StringComparison.OrdinalIgnoreCase))
                return 1;
            if (string.Equals(val, "east_armory", StringComparison.OrdinalIgnoreCase))
                return 2;
            if (string.Equals(val, "west_garage", StringComparison.OrdinalIgnoreCase))
                return 3;
            if (string.Equals(val, "radio_tower", StringComparison.OrdinalIgnoreCase))
                return 4;
            if (string.Equals(val, "basement", StringComparison.OrdinalIgnoreCase))
                return 5;
            if (string.Equals(val, "roof", StringComparison.OrdinalIgnoreCase))
                return 6;
            if (string.Equals(val, "tunnel", StringComparison.OrdinalIgnoreCase))
                return 7;

            // Deterministic FNV-1a mapping into bits 8..30 (23 slots) so custom zones never collide with 0..7 or sign bit 31.
            uint hash = 2166136261u;
            for (int i = 0; i < val.Length; i++)
            {
                char c = char.ToLowerInvariant(val[i]);
                hash ^= c;
                hash *= 16777619u;
            }
            return 8 + (int)(hash % 23u);
        }

        public static int GetZoneBitMask(ZoneId zoneId)
        {
            int idx = GetZoneBitIndex(zoneId);
            return idx < 0 ? 0 : (1 << idx);
        }

        public static bool IsZoneUnlocked(int unlockedZonesMask, int zoneBitIndex)
        {
            if (zoneBitIndex < 0 || zoneBitIndex > 30)
                return false;

            return (unlockedZonesMask & (1 << zoneBitIndex)) != 0;
        }

        public static bool IsZoneMaskUnlocked(int unlockedZonesMask, int zoneBitMask) =>
            zoneBitMask != 0 && (unlockedZonesMask & zoneBitMask) != 0;
    }

    /// <summary>
    /// End-of-wave last-3 sprint rules: accelerates standing non-boss zombies when <=3 remain
    /// with an empty spawn queue while strictly exempting Crawlers and SignalHusk Bosses (S016).
    /// </summary>
    public static class LastThreeSprintEvaluator
    {
        public static bool ShouldApplyLastThreeSprint(
            int remainingTotal,
            int pendingQueueCount,
            ZombieArchetype archetype,
            bool isAlive,
            bool isCrawler)
        {
            return isAlive &&
                   !isCrawler &&
                   archetype != ZombieArchetype.SignalHusk &&
                   pendingQueueCount == 0 &&
                   remainingTotal > 0 &&
                   remainingTotal <= BalanceCatalog.LastThreeSprintThreshold;
        }

        public static float ComputeEffectiveBaseSpeed(float baseSpeedMps, bool lastThreeActive, bool isCrawler)
        {
            float safeSpeed = float.IsNaN(baseSpeedMps) || float.IsInfinity(baseSpeedMps) || baseSpeedMps < 0f
                ? 0f
                : baseSpeedMps;

            return ComputeEffectiveBaseSpeed(
                ZombieArchetype.Shambler,
                safeSpeed,
                lastThreeActive,
                isCrawler,
                BalanceCatalog.DefaultLastThreeSprintSpeedMps,
                safeSpeed);
        }

        public static float ComputeEffectiveBaseSpeed(
            ZombieArchetype archetype,
            float baseSpeedMps,
            bool lastThreeActive,
            bool isCrawler,
            float sprintSpeedMps = BalanceCatalog.DefaultLastThreeSprintSpeedMps,
            float crawlerSpeedMps = BalanceCatalog.DefaultCrawlerMoveSpeedMps)
        {
            float safeCrawler = float.IsNaN(crawlerSpeedMps) || float.IsInfinity(crawlerSpeedMps) || crawlerSpeedMps < 0f
                ? BalanceCatalog.DefaultCrawlerMoveSpeedMps
                : crawlerSpeedMps;

            if (isCrawler)
                return safeCrawler;

            float safeBase = float.IsNaN(baseSpeedMps) || float.IsInfinity(baseSpeedMps) || baseSpeedMps < 0f
                ? 0f
                : baseSpeedMps;

            if (!lastThreeActive || archetype == ZombieArchetype.SignalHusk)
                return safeBase;

            float safeSprint = float.IsNaN(sprintSpeedMps) || float.IsInfinity(sprintSpeedMps) || sprintSpeedMps < 0f
                ? BalanceCatalog.DefaultLastThreeSprintSpeedMps
                : sprintSpeedMps;

            return Math.Max(safeBase, safeSprint);
        }

        public static float ComputeFinalMoveSpeed(
            ZombieArchetype archetype,
            float baseSpeedMps,
            bool lastThreeActive,
            bool isCrawler,
            bool isCryoSlowed,
            float howlerSpeedMultiplier,
            float sprintSpeedMps = BalanceCatalog.DefaultLastThreeSprintSpeedMps,
            float crawlerSpeedMps = BalanceCatalog.DefaultCrawlerMoveSpeedMps)
        {
            float speed = ComputeEffectiveBaseSpeed(
                archetype,
                baseSpeedMps,
                lastThreeActive,
                isCrawler,
                sprintSpeedMps,
                crawlerSpeedMps);

            if (!isCrawler &&
                !float.IsNaN(howlerSpeedMultiplier) &&
                !float.IsInfinity(howlerSpeedMultiplier) &&
                howlerSpeedMultiplier > 1.0f)
            {
                speed *= howlerSpeedMultiplier;
            }

            if (isCryoSlowed)
                speed *= 0.5f;

            return speed;
        }
    }

    /// <summary>
    /// Deterministic tactical Noise Decoy state machine (18m lure, 6s duration, 1.5s accelerated beep,
    /// 5.5m / 120 DMG detonation, SignalHusk boss immunity) (S016).
    /// </summary>
    public sealed class NoiseDecoyDomainState
    {
        public const float NormalBeepIntervalSeconds = 0.85f;
        public const float AcceleratedBeepIntervalSeconds = 0.25f;
        private const float TimeEpsilon = 1e-4f;

        private float _beepCooldownRemaining;

        public bool IsActive { get; private set; }
        public Vec3 LurePosition { get; private set; }
        public float RemainingSeconds { get; private set; }
        public float ElapsedSeconds { get; private set; }
        public bool IsAcceleratedBeepPhase =>
            IsActive && RemainingSeconds <= BalanceCatalog.NoiseDecoyAccelerateBeepFinalSeconds + TimeEpsilon;
        public bool JustEmittedBeepThisTick { get; private set; }
        public bool JustBeepedThisTick => JustEmittedBeepThisTick;
        public bool JustDetonatedThisTick { get; private set; }

        public static bool CanAttractArchetype(ZombieArchetype archetype) =>
            archetype != ZombieArchetype.SignalHusk;

        public static bool IsWithinLureRadius(Vec3 decoyPos, Vec3 zombiePos)
        {
            Vec3 delta = decoyPos - zombiePos;
            float distSq = delta.LengthSq;
            if (float.IsNaN(distSq) || float.IsInfinity(distSq))
                return false;

            float radius = BalanceCatalog.NoiseDecoyRadiusMeters;
            return distSq <= radius * radius;
        }

        public static bool IsWithinDetonationRadius(Vec3 decoyPos, Vec3 zombiePos)
        {
            Vec3 delta = decoyPos - zombiePos;
            float distSq = delta.LengthSq;
            if (float.IsNaN(distSq) || float.IsInfinity(distSq))
                return false;

            float radius = BalanceCatalog.NoiseDecoyDetonationRadiusMeters;
            return distSq <= radius * radius;
        }

        public void Activate(Vec3 lurePosition)
        {
            float x = float.IsNaN(lurePosition.X) || float.IsInfinity(lurePosition.X) ? 0f : lurePosition.X;
            float y = float.IsNaN(lurePosition.Y) || float.IsInfinity(lurePosition.Y) ? 0f : lurePosition.Y;
            float z = float.IsNaN(lurePosition.Z) || float.IsInfinity(lurePosition.Z) ? 0f : lurePosition.Z;

            IsActive = true;
            LurePosition = new Vec3(x, y, z);
            RemainingSeconds = BalanceCatalog.NoiseDecoyDurationSeconds;
            ElapsedSeconds = 0f;
            _beepCooldownRemaining = NormalBeepIntervalSeconds;
            JustEmittedBeepThisTick = false;
            JustDetonatedThisTick = false;
        }

        public void Tick(float dt)
        {
            JustEmittedBeepThisTick = false;
            JustDetonatedThisTick = false;

            if (!IsActive || dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt))
                return;

            ElapsedSeconds = Math.Min(BalanceCatalog.NoiseDecoyDurationSeconds, ElapsedSeconds + dt);
            RemainingSeconds = Math.Max(0f, BalanceCatalog.NoiseDecoyDurationSeconds - ElapsedSeconds);

            if (RemainingSeconds <= TimeEpsilon)
            {
                RemainingSeconds = 0f;
                ElapsedSeconds = BalanceCatalog.NoiseDecoyDurationSeconds;
                IsActive = false;
                JustDetonatedThisTick = true;
                _beepCooldownRemaining = 0f;
                return;
            }

            float activeInterval = IsAcceleratedBeepPhase
                ? AcceleratedBeepIntervalSeconds
                : NormalBeepIntervalSeconds;

            _beepCooldownRemaining -= dt;
            if (_beepCooldownRemaining > activeInterval)
                _beepCooldownRemaining = activeInterval;

            if (_beepCooldownRemaining <= TimeEpsilon)
            {
                JustEmittedBeepThisTick = true;
                while (_beepCooldownRemaining <= TimeEpsilon)
                    _beepCooldownRemaining += activeInterval;
            }
        }

        public void Reset()
        {
            IsActive = false;
            LurePosition = default;
            RemainingSeconds = 0f;
            ElapsedSeconds = 0f;
            _beepCooldownRemaining = 0f;
            JustEmittedBeepThisTick = false;
            JustDetonatedThisTick = false;
        }
    }

    /// <summary>
    /// Snapshot of a co-op player's targetability for downed-threat weighting (S016).
    /// </summary>
    public readonly struct PlayerTargetCandidate
    {
        public MatchPlayerId PlayerId { get; }
        public Vec3 Position { get; }
        public bool IsAlive { get; }
        public bool IsDowned { get; }

        public PlayerTargetCandidate(MatchPlayerId playerId, Vec3 position, bool isAlive, bool isDowned)
        {
            PlayerId = playerId;
            Position = position;
            IsAlive = isAlive;
            IsDowned = isDowned;
        }
    }

    /// <summary>
    /// Zero-allocation co-op target selector prioritizing standing players over downed players
    /// using <see cref="BalanceCatalog.DefaultDownedPlayerThreatWeight"/> (S016).
    /// </summary>
    public static class DownedPlayerThreatEvaluator
    {
        public static int SelectBestTargetIndex(
            Vec3 zombiePosition,
            ReadOnlySpan<PlayerTargetCandidate> players,
            float downedThreatWeight = BalanceCatalog.DefaultDownedPlayerThreatWeight)
        {
            if (players.Length == 0)
                return -1;

            float safeWeight = float.IsNaN(downedThreatWeight) || float.IsInfinity(downedThreatWeight) || downedThreatWeight < 0f
                ? BalanceCatalog.DefaultDownedPlayerThreatWeight
                : downedThreatWeight;

            int bestIndex = -1;
            float bestScore = float.NegativeInfinity;

            for (int i = 0; i < players.Length; i++)
            {
                ref readonly PlayerTargetCandidate candidate = ref players[i];
                if (!candidate.IsAlive)
                    continue;

                float distSq = (candidate.Position - zombiePosition).LengthSq;
                if (float.IsNaN(distSq) || float.IsInfinity(distSq))
                    continue;

                float dist = (float)Math.Sqrt(distSq);
                float weight = candidate.IsDowned ? safeWeight : 1.0f;
                float score = weight / (dist + 1.0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }
    }
}
