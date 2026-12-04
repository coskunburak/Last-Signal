using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEngine;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// Zero-allocation 1.8m forward cone quick-melee resolver for S009 (CrowbarLowPoly &amp; Emergency Shove).
    /// Applies full melee damage + stagger to the nearest visible zombie and shoves adjacent cone zombies.
    /// </summary>
    public sealed class CoopQuickMeleeResolver
    {
        private const int MaxShoveSecondaryTargets = 4;

        private readonly Collider[] _overlapBuffer = new Collider[32];
        private readonly RaycastHit[] _blockerBuffer = new RaycastHit[16];
        private readonly CoopZombieAgent[] _shoveBuffer = new CoopZombieAgent[8];
        private readonly int[] _seenEntityKeys = new int[16];

        public Vector3 LastImpactPoint { get; private set; }

        public bool ResolveConeStrike(
            Vector3 eyeOrigin,
            Vector3 eyeDirection,
            float rangeMeters,
            float coneMinDot,
            int damage,
            float staggerSeconds,
            int layerMask,
            Transform selfRoot,
            CoopPlayerController attacker,
            GameObject instigator,
            out MeleeStrikeResult result)
        {
            result = default;
            LastImpactPoint = eyeOrigin;
            if (rangeMeters <= 0f || damage <= 0)
                return false;

            Vector3 forward = eyeDirection.sqrMagnitude > 0.000001f ? eyeDirection.normalized : Vector3.forward;
            int safeMask = (layerMask == 0 ? CoopBallisticsResolver.DefaultSafeHitMask : layerMask)
                & ~(1 << 2)
                & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

            int overlapCount = Physics.OverlapSphereNonAlloc(
                eyeOrigin, rangeMeters, _overlapBuffer, safeMask, QueryTriggerInteraction.Ignore);

            CoopZombieAgent nearestAgent = null;
            IDamageable nearestDamageable = null;
            Collider nearestCollider = null;
            Vector3 nearestPoint = default;
            float nearestDist = float.MaxValue;
            int nearestKey = 0;

            int shoveCount = 0;
            int seenCount = 0;

            for (int i = 0; i < overlapCount; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null)
                    continue;
                if (selfRoot != null && (col.transform == selfRoot || col.transform.IsChildOf(selfRoot)))
                    continue;

                CoopZombieHitbox hitbox = col.GetComponent<CoopZombieHitbox>();
                CoopZombieAgent agent = hitbox != null ? hitbox.Agent : col.GetComponentInParent<CoopZombieAgent>();
                IDamageable dmg = null;

                if (agent != null)
                {
                    if (agent.IsDead)
                        continue;
                }
                else
                {
                    dmg = ResolveDamageable(col);
                    if (dmg == null || !dmg.IsAlive)
                        continue;
                }

                Vector3 closest = col.ClosestPoint(eyeOrigin);
                Vector3 delta = closest - eyeOrigin;
                float dist = delta.magnitude;
                if (dist > rangeMeters)
                    continue;

                if (dist > 0.05f && Vector3.Dot(forward, delta / dist) < coneMinDot)
                    continue;

                if (IsBlockedByWorld(eyeOrigin, closest, dist, safeMask, selfRoot))
                    continue;

                int entityKey = agent != null
                    ? (agent.EntityId != 0 ? agent.EntityId : RuntimeHelpers.GetHashCode(agent))
                    : RuntimeHelpers.GetHashCode(Canonical(dmg));

                if (agent != null && !ContainsSeen(entityKey, seenCount))
                {
                    if (seenCount < _seenEntityKeys.Length)
                        _seenEntityKeys[seenCount++] = entityKey;
                    if (shoveCount < _shoveBuffer.Length)
                        _shoveBuffer[shoveCount++] = agent;
                }

                if (dist < nearestDist)
                {
                    nearestDist = dist;
                    nearestAgent = agent;
                    nearestDamageable = agent == null ? Canonical(dmg) : null;
                    nearestCollider = col;
                    nearestPoint = closest;
                    nearestKey = entityKey;
                }
            }

            if (nearestAgent != null)
            {
                LastImpactPoint = nearestPoint;
                bool killed = nearestAgent.ApplyMeleeDamage(damage, attacker, staggerSeconds, forward);
                int staggeredCount = (!killed && staggerSeconds > 0f && nearestAgent.Archetype != ZombieArchetype.SignalHusk) ? 1 : 0;
                int secondaryApplied = 0;

                for (int i = 0; i < shoveCount; i++)
                {
                    CoopZombieAgent other = _shoveBuffer[i];
                    _shoveBuffer[i] = null;
                    if (other == null || other == nearestAgent || other.IsDead)
                        continue;
                    if (secondaryApplied >= MaxShoveSecondaryTargets)
                        continue;

                    if (staggerSeconds > 0f && other.Archetype != ZombieArchetype.SignalHusk)
                    {
                        other.ApplyShoveStagger(staggerSeconds, forward);
                        staggeredCount++;
                        secondaryApplied++;
                    }
                }

                result = new MeleeStrikeResult(
                    hit: true,
                    zombieId: unchecked((ushort)nearestKey),
                    isKill: killed,
                    staggerSeconds: staggerSeconds,
                    damageApplied: damage,
                    shoveTargetCount: staggeredCount,
                    signalPointsAwarded: killed ? BalanceCatalog.MeleeKillSpReward : BalanceCatalog.MeleeHitSpReward);
                return true;
            }

            for (int i = 0; i < shoveCount; i++)
                _shoveBuffer[i] = null;

            if (nearestDamageable != null)
            {
                LastImpactPoint = nearestPoint;
                nearestDamageable.TakeDamage(new DamageInfo
                {
                    Amount = damage,
                    BaseAmount = damage,
                    Multiplier = 1f,
                    HitCollider = nearestCollider,
                    Direction = forward,
                    Category = DamageCategory.Melee,
                    SourcePosition = eyeOrigin,
                    HitPoint = nearestPoint,
                    HitNormal = -forward,
                    Instigator = instigator
                });

                bool killed = !nearestDamageable.IsAlive;
                result = new MeleeStrikeResult(
                    hit: true,
                    zombieId: unchecked((ushort)nearestKey),
                    isKill: killed,
                    staggerSeconds: staggerSeconds,
                    damageApplied: damage,
                    shoveTargetCount: killed ? 0 : 1,
                    signalPointsAwarded: killed ? BalanceCatalog.MeleeKillSpReward : BalanceCatalog.MeleeHitSpReward);
                return true;
            }

            return false;
        }

        private bool ContainsSeen(int key, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (_seenEntityKeys[i] == key)
                    return true;
            }
            return false;
        }

        private bool IsBlockedByWorld(Vector3 origin, Vector3 targetPoint, float distance, int mask, Transform selfRoot)
        {
            if (distance <= 0.05f)
                return false;

            Vector3 dir = (targetPoint - origin) / distance;
            int hitCount = Physics.RaycastNonAlloc(origin, dir, _blockerBuffer, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = _blockerBuffer[i].collider;
                if (c == null)
                    continue;
                if (selfRoot != null && (c.transform == selfRoot || c.transform.IsChildOf(selfRoot)))
                    continue;
                if (c.GetComponent<CoopZombieHitbox>() != null || c.GetComponentInParent<CoopZombieAgent>() != null)
                    continue;
                if (ResolveDamageable(c) != null)
                    continue;
                if (_blockerBuffer[i].distance < distance - 0.05f)
                    return true;
            }
            return false;
        }

        private static IDamageable ResolveDamageable(Collider c)
        {
            ZombieHitRegion region = c.GetComponent<ZombieHitRegion>();
            return region != null ? region : c.GetComponentInParent<IDamageable>();
        }

        private static IDamageable Canonical(IDamageable d) => d is ZombieHitRegion r ? r.Owner : d;
    }
}
