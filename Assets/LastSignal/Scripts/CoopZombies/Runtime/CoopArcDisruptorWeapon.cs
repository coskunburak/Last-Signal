using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    // Sprint S041 — Authoritative Architectural Contract
    // Namespace: LastSignal.CoopZombies.Runtime
    [DisallowMultipleComponent]
    public sealed class CoopArcDisruptorWeapon : MonoBehaviour
    {
        private const int MaxCandidateCapacity = 48;
        private const int MaxHopCapacity = 8;

        public int MaxChainTargets = BalanceCatalog.ArcDisruptorMaxChainTargets;
        public float ChainRadiusMeters = BalanceCatalog.ArcDisruptorChainRadiusMeters;
        public float StunSeconds = BalanceCatalog.ArcDisruptorStunSeconds;

        private readonly RaycastHit[] _rayHits = new RaycastHit[16];
        private readonly Collider[] _overlapColliders = new Collider[MaxCandidateCapacity];
        private readonly CoopZombieAgent[] _candidateAgents = new CoopZombieAgent[MaxCandidateCapacity];
        private readonly ArcChainCandidate[] _domainCandidates = new ArcChainCandidate[MaxCandidateCapacity];
        private readonly ArcChainHopResult[] _hopResults = new ArcChainHopResult[MaxHopCapacity];
        private readonly int[] _visitedEntityScratch = new int[MaxHopCapacity];
        private readonly Vector3[] _chainEndpoints = new Vector3[ArcDisruptorChainPacket.MaxEndpoints];

        private int _zombieHitboxMask;
        private int _environmentMask;
        private int _interactableMask;
        private int _combinedFireMask;
        private bool _masksCached;

        private CoopZombieMatchController _match;
        private CoopChainArcVfx _chainVfx;
        private CoopWeaponNetworkBridge _networkBridge;
        private CoopVfxPoolManager _fallbackVfxPool;

        public int LastTargetsHitCount { get; private set; }
        public long TotalShotsChainsExecuted { get; private set; }

        private void Awake()
        {
            CacheLayerMasks();
            CacheRuntimeDependencies();
        }

        private void OnDisable()
        {
            _chainVfx?.ClearAllActive();
        }

        public void Configure(
            CoopZombieMatchController match,
            CoopChainArcVfx chainVfx,
            CoopWeaponNetworkBridge networkBridge = null,
            CoopVfxPoolManager fallbackVfxPool = null)
        {
            _match = match;
            _chainVfx = chainVfx;
            _networkBridge = networkBridge;
            _fallbackVfxPool = fallbackVfxPool;
            CacheLayerMasks();
        }

        public bool FireAuthoritative(
            uint shotId,
            Vector3 muzzleOrigin,
            Vector3 eyeOrigin,
            Vector3 aimDirection,
            OverclockTier overclockTier,
            CoopPlayerController attacker,
            int attackerSlot,
            out int totalTargetsHit)
        {
            totalTargetsHit = 0;
            CacheLayerMasks();
            CacheRuntimeDependencies();

            Vector3 dir = aimDirection.sqrMagnitude > 1e-6f ? aimDirection.normalized : Vector3.forward;
            ArcDisruptorTuning tuning = BuildEffectiveTuning(overclockTier);

            int hitCount = Physics.RaycastNonAlloc(
                eyeOrigin,
                dir,
                _rayHits,
                85f,
                _combinedFireMask,
                QueryTriggerInteraction.Ignore);

            CoopZombieAgent primaryAgent = null;
            Vector3 primaryHitPoint = eyeOrigin + dir * 85f;
            float bestZombieDist = float.MaxValue;
            float bestEnvDist = float.MaxValue;
            Vector3 bestEnvPoint = primaryHitPoint;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _rayHits[i];
                if (hit.collider == null)
                    continue;
                if (attacker != null && hit.collider.transform.IsChildOf(attacker.transform))
                    continue;

                if (hit.collider.TryGetComponent<CoopZombieHitbox>(out CoopZombieHitbox hitbox) &&
                    hitbox.Agent != null &&
                    !hitbox.Agent.IsDead)
                {
                    if (hit.distance < bestZombieDist)
                    {
                        bestZombieDist = hit.distance;
                        primaryAgent = hitbox.Agent;
                        primaryHitPoint = hit.point;
                    }
                    continue;
                }

                CoopZombieAgent directAgent = hit.collider.GetComponentInParent<CoopZombieAgent>();
                if (directAgent != null && !directAgent.IsDead)
                {
                    if (hit.distance < bestZombieDist)
                    {
                        bestZombieDist = hit.distance;
                        primaryAgent = directAgent;
                        primaryHitPoint = hit.point;
                    }
                    continue;
                }

                if (hit.distance < bestEnvDist)
                {
                    bestEnvDist = hit.distance;
                    bestEnvPoint = hit.point;
                }
            }

            if (primaryAgent != null && bestZombieDist <= bestEnvDist)
            {
                ExecuteChainFromPrimary(
                    primaryAgent,
                    muzzleOrigin,
                    primaryHitPoint,
                    overclockTier,
                    attacker,
                    attackerSlot,
                    shotId,
                    applyPrimaryDamage: true,
                    out totalTargetsHit);
                return true;
            }

            // Environment / miss bolt
            _chainEndpoints[0] = muzzleOrigin;
            _chainEndpoints[1] = bestEnvDist < float.MaxValue ? bestEnvPoint : primaryHitPoint;
            DispatchChainVisuals(overclockTier, attackerSlot, shotId, endpointCount: 2);
            LastTargetsHitCount = 0;
            return false;
        }

        public void ExecuteChainFromPrimary(
            CoopZombieAgent primaryTarget,
            Vector3 muzzleOrigin,
            Vector3 primaryHitPoint,
            OverclockTier overclockTier,
            CoopPlayerController attacker,
            int attackerSlot,
            uint shotSeed,
            bool applyPrimaryDamage,
            out int totalTargetsHit)
        {
            totalTargetsHit = 0;
            if (primaryTarget == null || primaryTarget.IsDead)
                return;

            using (CoopProfilerMarkers.ArcDisruptorChain.Auto())
            {
                CacheLayerMasks();
                CacheRuntimeDependencies();

                ArcDisruptorTuning tuning = BuildEffectiveTuning(overclockTier);
                int primaryEntityId = ResolveAgentEntityId(primaryTarget);
                Vector3 primaryCenter = primaryTarget.BodyWorldCenter;

                int candidateCount = GatherUniqueLivingCandidates(
                    primaryTarget,
                    primaryEntityId,
                    primaryCenter,
                    tuning.ChainRadiusMeters * Math.Max(1, tuning.MaxChainTargets));

                if (candidateCount <= 0)
                    return;

                int hopCount = ArcDisruptorChainSolver.SolveChain(
                    primaryEntityId,
                    new ReadOnlySpan<ArcChainCandidate>(_domainCandidates, 0, candidateCount),
                    in tuning,
                    _hopResults,
                    _visitedEntityScratch);

                if (hopCount <= 0)
                    return;

                _chainEndpoints[0] = muzzleOrigin;
                int endpointCount = 1;

                for (int h = 0; h < hopCount; h++)
                {
                    ArcChainHopResult hop = _hopResults[h];
                    if (hop.TargetIndex < 0 || hop.TargetIndex >= candidateCount)
                        continue;

                    CoopZombieAgent agent = _candidateAgents[hop.TargetIndex];
                    if (agent == null || agent.IsDead)
                        continue;

                    if (endpointCount < _chainEndpoints.Length)
                        _chainEndpoints[endpointCount++] = h == 0 && primaryHitPoint != Vector3.zero
                            ? Vector3.Lerp(agent.BodyWorldCenter, primaryHitPoint, 0.35f)
                            : agent.BodyWorldCenter;

                    int dmgToApply = (h == 0 && !applyPrimaryDamage)
                        ? 0
                        : Mathf.Max(1, Mathf.RoundToInt(hop.DamageDealt));

                    agent.ApplyArcDisruptorStun(
                        hop.StunDurationSec,
                        dmgToApply,
                        attacker,
                        attackerSlot);
                    totalTargetsHit++;
                }

                // Clear agent refs in scratch to avoid retaining references
                for (int i = 0; i < candidateCount; i++)
                    _candidateAgents[i] = null;

                LastTargetsHitCount = totalTargetsHit;
                TotalShotsChainsExecuted++;

                if (endpointCount >= 2)
                    DispatchChainVisuals(overclockTier, attackerSlot, shotSeed, endpointCount);
            }
        }

        private ArcDisruptorTuning BuildEffectiveTuning(OverclockTier tier)
        {
            ArcDisruptorTuning baseTuning = BalanceCatalog.GetArcDisruptorTuning(tier);
            if (tier == OverclockTier.Tier0)
            {
                return new ArcDisruptorTuning(
                    baseTuning.BaseDamage,
                    Mathf.Clamp(MaxChainTargets, 1, MaxHopCapacity),
                    Mathf.Max(0.5f, ChainRadiusMeters),
                    Mathf.Max(0.1f, StunSeconds),
                    baseTuning.ChainDamageFalloff,
                    baseTuning.SupplyBoxWeightRatio);
            }

            return new ArcDisruptorTuning(
                baseTuning.BaseDamage,
                Mathf.Clamp(baseTuning.MaxChainTargets, 1, MaxHopCapacity),
                Mathf.Max(0.5f, baseTuning.ChainRadiusMeters),
                Mathf.Max(0.1f, baseTuning.StunSeconds),
                baseTuning.ChainDamageFalloff,
                baseTuning.SupplyBoxWeightRatio);
        }

        private int GatherUniqueLivingCandidates(
            CoopZombieAgent primaryTarget,
            int primaryEntityId,
            Vector3 origin,
            float searchRadiusMeters)
        {
            int count = 0;
            AddCandidateIfUnique(primaryTarget, primaryEntityId, ref count);

            float clampedRadius = Mathf.Clamp(searchRadiusMeters, 1f, 36f);
            int overlapCount = Physics.OverlapSphereNonAlloc(
                origin,
                clampedRadius,
                _overlapColliders,
                _zombieHitboxMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < overlapCount && count < MaxCandidateCapacity; i++)
            {
                Collider col = _overlapColliders[i];
                if (col == null)
                    continue;

                CoopZombieAgent agent = null;
                if (col.TryGetComponent<CoopZombieHitbox>(out CoopZombieHitbox hitbox))
                    agent = hitbox.Agent;
                else
                    agent = col.GetComponentInParent<CoopZombieAgent>();

                if (agent == null || agent.IsDead)
                    continue;

                AddCandidateIfUnique(agent, ResolveAgentEntityId(agent), ref count);
            }

            if (_match != null && _match.ActiveAgents != null)
            {
                IReadOnlyList<CoopZombieAgent> active = _match.ActiveAgents;
                float searchSq = clampedRadius * clampedRadius;
                for (int i = 0; i < active.Count && count < MaxCandidateCapacity; i++)
                {
                    CoopZombieAgent agent = active[i];
                    if (agent == null || agent.IsDead)
                        continue;

                    Vector3 d = agent.BodyWorldCenter - origin;
                    if (d.x * d.x + d.y * d.y + d.z * d.z > searchSq)
                        continue;

                    AddCandidateIfUnique(agent, ResolveAgentEntityId(agent), ref count);
                }
            }

            return count;
        }

        private void AddCandidateIfUnique(CoopZombieAgent agent, int entityId, ref int count)
        {
            if (agent == null || agent.IsDead || count >= MaxCandidateCapacity)
                return;

            for (int i = 0; i < count; i++)
            {
                if (_domainCandidates[i].EntityId == entityId || ReferenceEquals(_candidateAgents[i], agent))
                    return;
            }

            Vector3 center = agent.BodyWorldCenter;
            _candidateAgents[count] = agent;
            _domainCandidates[count] = new ArcChainCandidate(
                entityId,
                center.x,
                center.y,
                center.z,
                isAlive: !agent.IsDead,
                isBoss: agent.Archetype == ZombieArchetype.SignalHusk);
            count++;
        }

        private void DispatchChainVisuals(OverclockTier tier, int attackerSlot, uint shotSeed, int endpointCount)
        {
            if (_chainVfx != null)
            {
                _chainVfx.PlayChain(_chainEndpoints, endpointCount, tier, shotSeed);
            }
            else if (_fallbackVfxPool != null)
            {
                for (int i = 0; i < endpointCount - 1; i++)
                    _fallbackVfxPool.SpawnArcChainBeam(_chainEndpoints[i], _chainEndpoints[i + 1]);
            }

            bool hasRemotePeers = _match != null &&
                                  _match.Transport != null &&
                                  _match.Transport.IsHost &&
                                  _match.Transport.ConnectedPlayerCount > 1;
            if (hasRemotePeers && _networkBridge != null)
            {
                byte safeSlot = (byte)Mathf.Clamp(attackerSlot > 0 ? attackerSlot : _match.LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers);
                _networkBridge.BroadcastArcChainVfx(safeSlot, tier, shotSeed, _chainEndpoints, endpointCount);
            }
        }

        private void CacheLayerMasks()
        {
            if (_masksCached)
                return;

            _masksCached = true;
            int zombieHitboxLayer = LayerMask.NameToLayer("ZombieHitbox");
            int environmentLayer = LayerMask.NameToLayer("Environment");
            int interactableLayer = LayerMask.NameToLayer("Interactable");

            int safeFallback = ~(1 << 2) & ~(1 << 29);
            _zombieHitboxMask = zombieHitboxLayer >= 0 ? (1 << zombieHitboxLayer) : safeFallback;
            _environmentMask = environmentLayer >= 0 ? (1 << environmentLayer) : safeFallback;
            _interactableMask = interactableLayer >= 0 ? (1 << interactableLayer) : safeFallback;
            _combinedFireMask = (zombieHitboxLayer >= 0 && environmentLayer >= 0)
                ? (_zombieHitboxMask | _environmentMask)
                : safeFallback;
        }

        private void CacheRuntimeDependencies()
        {
            if (_match == null)
                _match = CoopZombieMatchController.Instance;
            if (_chainVfx == null)
                _chainVfx = GetComponent<CoopChainArcVfx>() ?? CoopChainArcVfx.Instance;
            if (_chainVfx == null && _match != null)
                _chainVfx = _match.GetComponent<CoopChainArcVfx>();
            if (_chainVfx == null)
                _chainVfx = gameObject.AddComponent<CoopChainArcVfx>();
            if (_networkBridge == null && _match != null)
                _networkBridge = _match.WeaponNetworkBridge;
            if (_fallbackVfxPool == null)
                _fallbackVfxPool = GetComponent<CoopVfxPoolManager>();
        }

        private static int ResolveAgentEntityId(CoopZombieAgent agent)
        {
            return agent.EntityId != 0 ? agent.EntityId : agent.GetEntityId().GetHashCode();
        }
    }
}
