using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Fair spawn node selector (S016):
    /// Filters spawn nodes by unlocked zone bitmask, minimum player distance (8m),
    /// forward 70-degree frustum (18m) with unobstructed LOS, and falls back cleanly
    /// to the farthest unlocked node when all nodes are blocked. Zero steady-state allocations.
    /// </summary>
    public sealed class CoopSpawnNodeSelector
    {
        private readonly List<CoopZombieSpawnPoint> _nodes = new List<CoopZombieSpawnPoint>(16);
        private readonly List<int> _nodeZoneBits = new List<int>(16);
        private readonly List<Vector3> _nodePositions = new List<Vector3>(16);
        private readonly RaycastHit[] _losHits = new RaycastHit[16];

        private int _enemyHitRegionLayer = 8;
        private int _losMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer) & ~(1 << 8);
        private bool _losMaskInitialized;
        private int _roundRobinCursor;

        public int NodeCount => _nodes.Count;
        public int TotalSelections { get; private set; }
        public int FallbackSelections { get; private set; }
        public CoopZombieSpawnPoint LastSelectedPoint { get; private set; }

        public void ConfigureNodes(IReadOnlyList<CoopZombieSpawnPoint> nodes)
        {
            _nodes.Clear();
            _nodeZoneBits.Clear();
            _nodePositions.Clear();
            _roundRobinCursor = 0;
            LastSelectedPoint = null;

            if (nodes == null)
                return;

            for (int i = 0; i < nodes.Count; i++)
            {
                CoopZombieSpawnPoint pt = nodes[i];
                if (pt == null)
                    continue;

                _nodes.Add(pt);
                _nodeZoneBits.Add(SpawnNodeFilterDomain.GetZoneBitIndex(pt.ZoneId));
                _nodePositions.Add(pt.transform.position);
            }
        }

        public Transform SelectValidNode(int unlockedZonesMask, ReadOnlySpan<PlayerViewFrustum> players)
        {
            CoopZombieSpawnPoint pt = SelectValidSpawnPoint(unlockedZonesMask, players, out _);
            return pt != null ? pt.transform : null;
        }

        public CoopZombieSpawnPoint SelectValidSpawnPoint(
            int unlockedZonesMask,
            ReadOnlySpan<PlayerViewFrustum> players,
            out bool usedFallback)
        {
            usedFallback = false;
            int count = _nodes.Count;
            if (count == 0)
            {
                LastSelectedPoint = null;
                return null;
            }

            int start = (_roundRobinCursor % count + count) % count;

            for (int i = 0; i < count; i++)
            {
                int idx = (start + i) % count;
                CoopZombieSpawnPoint node = _nodes[idx];
                if (node == null || !SpawnNodeFilterDomain.IsZoneUnlocked(unlockedZonesMask, _nodeZoneBits[idx]))
                    continue;

                if (!IsNodeBlockedByAnyPlayer(_nodePositions[idx], players))
                {
                    _roundRobinCursor = (idx + 1) % count;
                    TotalSelections++;
                    LastSelectedPoint = node;
                    usedFallback = false;
                    return node;
                }
            }

            CoopZombieSpawnPoint fallback = SelectFarthestUnlockedNodeFromPlayers(
                unlockedZonesMask,
                players,
                start,
                out int fallbackIdx);

            if (fallback != null)
            {
                _roundRobinCursor = (fallbackIdx + 1) % count;
                TotalSelections++;
                FallbackSelections++;
                LastSelectedPoint = fallback;
                usedFallback = true;
            }
            else
            {
                LastSelectedPoint = null;
            }

            return fallback;
        }

        public CoopZombieSpawnPoint SelectNearestValidNodeToPoint(
            int unlockedZonesMask,
            ReadOnlySpan<PlayerViewFrustum> players,
            Vector3 referencePoint,
            out bool usedFallback)
        {
            usedFallback = false;
            int count = _nodes.Count;
            if (count == 0)
            {
                LastSelectedPoint = null;
                return null;
            }

            CoopZombieSpawnPoint bestNode = null;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < count; i++)
            {
                CoopZombieSpawnPoint node = _nodes[i];
                if (node == null || !SpawnNodeFilterDomain.IsZoneUnlocked(unlockedZonesMask, _nodeZoneBits[i]))
                    continue;

                Vector3 nodePos = _nodePositions[i];
                if (IsNodeBlockedByAnyPlayer(nodePos, players))
                    continue;

                Vector3 delta = nodePos - referencePoint;
                float distSq = delta.x * delta.x + delta.y * delta.y + delta.z * delta.z;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestNode = node;
                }
            }

            if (bestNode != null)
            {
                TotalSelections++;
                LastSelectedPoint = bestNode;
                usedFallback = false;
                return bestNode;
            }

            int start = (_roundRobinCursor % count + count) % count;
            CoopZombieSpawnPoint fallback = SelectFarthestUnlockedNodeFromPlayers(
                unlockedZonesMask,
                players,
                start,
                out _);

            if (fallback != null)
            {
                TotalSelections++;
                FallbackSelections++;
                LastSelectedPoint = fallback;
                usedFallback = true;
            }
            else
            {
                LastSelectedPoint = null;
            }

            return fallback;
        }

        public static int BuildUnlockedZonesMask(IEnumerable<ZoneId> unlockedZones)
        {
            if (unlockedZones == null)
                return 0;

            int mask = 0;
            if (unlockedZones is HashSet<ZoneId> set)
            {
                foreach (ZoneId zone in set)
                    mask |= SpawnNodeFilterDomain.GetZoneBitMask(zone);
                return mask;
            }

            foreach (ZoneId zone in unlockedZones)
                mask |= SpawnNodeFilterDomain.GetZoneBitMask(zone);
            return mask;
        }

        private CoopZombieSpawnPoint SelectFarthestUnlockedNodeFromPlayers(
            int unlockedZonesMask,
            ReadOnlySpan<PlayerViewFrustum> players,
            int startIndex,
            out int selectedIndex)
        {
            int count = _nodes.Count;
            CoopZombieSpawnPoint bestNode = null;
            selectedIndex = -1;
            float bestMinDistSq = -1f;

            for (int i = 0; i < count; i++)
            {
                int idx = (startIndex + i) % count;
                CoopZombieSpawnPoint node = _nodes[idx];
                if (node == null || !SpawnNodeFilterDomain.IsZoneUnlocked(unlockedZonesMask, _nodeZoneBits[idx]))
                    continue;

                Vector3 nodePos = _nodePositions[idx];
                float minDistSq;
                if (players.Length == 0)
                {
                    minDistSq = float.MaxValue;
                }
                else
                {
                    minDistSq = float.MaxValue;
                    for (int p = 0; p < players.Length; p++)
                    {
                        Vec3 pPos = players[p].Position;
                        float dx = nodePos.x - pPos.X;
                        float dy = nodePos.y - pPos.Y;
                        float dz = nodePos.z - pPos.Z;
                        float dSq = dx * dx + dy * dy + dz * dz;
                        if (dSq < minDistSq)
                            minDistSq = dSq;
                    }
                }

                if (minDistSq > bestMinDistSq)
                {
                    bestMinDistSq = minDistSq;
                    bestNode = node;
                    selectedIndex = idx;
                }
            }

            return bestNode;
        }

        private bool IsNodeBlockedByAnyPlayer(Vector3 nodePos, ReadOnlySpan<PlayerViewFrustum> players)
        {
            if (players.Length == 0)
                return false;

            Vec3 nodeVec = new Vec3(nodePos.x, nodePos.y, nodePos.z);
            for (int p = 0; p < players.Length; p++)
            {
                ref readonly PlayerViewFrustum player = ref players[p];
                if (SpawnNodeFilterDomain.IsWithinMinDistance(nodeVec, player.Position))
                    return true;

                if (SpawnNodeFilterDomain.IsInsideForwardFrustum(nodeVec, in player))
                {
                    bool hasLos = HasUnobstructedLos(player.Position, nodePos);
                    if (SpawnNodeFilterDomain.IsBlockedByPlayer(nodeVec, in player, hasLos))
                        return true;
                }
            }

            return false;
        }

        private void EnsureLosMaskInitialized()
        {
            if (_losMaskInitialized)
                return;

            int hitRegionLayer = LayerMask.NameToLayer("EnemyHitRegion");
            _enemyHitRegionLayer = hitRegionLayer >= 0 ? hitRegionLayer : 8;
            _losMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer) & ~(1 << _enemyHitRegionLayer);
            _losMaskInitialized = true;
        }

        private bool HasUnobstructedLos(Vec3 playerPos, Vector3 nodePos)
        {
            EnsureLosMaskInitialized();

            Vector3 eyePos = new Vector3(playerPos.X, playerPos.Y + 1.55f, playerPos.Z);
            Vector3 targetPos = new Vector3(nodePos.x, nodePos.y + 1.1f, nodePos.z);
            Vector3 delta = targetPos - eyePos;
            float distSq = delta.sqrMagnitude;
            if (distSq <= 0.0001f)
                return true;

            float dist = Mathf.Sqrt(distSq);
            int hitCount = Physics.RaycastNonAlloc(
                eyePos,
                delta / dist,
                _losHits,
                dist,
                _losMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _losHits[i].collider;
                if (col == null || col.isTrigger)
                    continue;

                int layer = col.gameObject.layer;
                if (layer == 2 || layer == CoopWeaponViewModelRig.ViewModelLayer || layer == _enemyHitRegionLayer)
                    continue;

                if (col.TryGetComponent<CoopZombieHitbox>(out _) ||
                    col.TryGetComponent<CoopZombieAgent>(out _) ||
                    col.TryGetComponent<CoopPlayerController>(out _) ||
                    col.GetComponentInParent<CoopZombieAgent>() != null ||
                    col.GetComponentInParent<CoopPlayerController>() != null)
                {
                    continue;
                }

                return false;
            }

            return true;
        }
    }
}
