using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using Unity.Profiling;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    // Sprint S017 — Authoritative Architectural Contract
    public interface IAmmoModProcessor
    {
        void OnZombieHit(AmmoModType mod, CoopZombieAgent target, float baseDamage, float now);
    }

    /// <summary>
    /// Host-authoritative zero-alloc Signal Ammo Mod processor (S017 WP-05):
    /// Incendiary (20% / 10s ICD / 4s burn 35% dps + 2-target spread),
    /// CryoSlow (25% / 6s ICD / 4s -50% move + 15% shatter bonus),
    /// ArcChain (15% / 12s ICD / 3-target chain + 1.0s stun + 85 dmg),
    /// ArmorShred (30% / 4s ICD / permanent ArmoredRiot shatter + +40% vs SignalHusk).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopAmmoModProcessor : MonoBehaviour, IAmmoModProcessor
    {
        private static readonly ProfilerMarker AmmoModMarker = new ProfilerMarker("LastSignal.Combat.AmmoModProc");

        private readonly AmmoModProcTracker _tracker = new AmmoModProcTracker();
        private readonly CoopZombieAgent[] _neighborScratch = new CoopZombieAgent[BalanceCatalog.ArcChainMaxTargets];
        private readonly float[] _neighborDistSqScratch = new float[BalanceCatalog.ArcChainMaxTargets];

        private CoopZombieMatchController _match;
        private CoopPlayerController _owner;
        private CoopVfxPoolManager _vfxPool;
        private CoopPriorityAudioDirector _audioDirector;

        public AmmoModProcTracker Tracker => _tracker;
        public int IncendiaryProcCount { get; private set; }
        public int CryoSlowProcCount { get; private set; }
        public int ArcChainProcCount { get; private set; }
        public int ArmorShredProcCount { get; private set; }
        public AmmoModType LastProcMod { get; private set; } = AmmoModType.None;
        public float LastProcTime { get; private set; } = float.NegativeInfinity;

        private void Awake()
        {
            CacheReferences();
        }

        public void Configure(
            CoopZombieMatchController match,
            CoopPlayerController owner,
            CoopVfxPoolManager vfxPool = null,
            CoopPriorityAudioDirector audioDirector = null)
        {
            _match = match;
            _owner = owner;
            if (vfxPool != null) _vfxPool = vfxPool;
            if (audioDirector != null) _audioDirector = audioDirector;
            CacheReferences();
        }

        public void ResetSession(uint seed = 0x517A017u)
        {
            _tracker.Reset(seed);
            IncendiaryProcCount = 0;
            CryoSlowProcCount = 0;
            ArcChainProcCount = 0;
            ArmorShredProcCount = 0;
            LastProcMod = AmmoModType.None;
            LastProcTime = float.NegativeInfinity;
        }

        public void SetForceNextProcForTest(bool force) => _tracker.SetForceNextProcForTest(force);

        public void OnZombieHit(AmmoModType mod, CoopZombieAgent target, float baseDamage, float now)
        {
            if (mod == AmmoModType.None || target == null)
                return;

            using (AmmoModMarker.Auto())
            {
                if (!_tracker.TryRollProc(mod, now, out AmmoModSpec spec))
                    return;

                CacheReferences();
                LastProcMod = mod;
                LastProcTime = now;

                Vector3 targetPos = target.BodyWorldCenter;
                _vfxPool?.SpawnAmmoModProcVfx(mod, targetPos);
                _audioDirector?.PlayAmmoModProc(mod, targetPos);

                switch (mod)
                {
                    case AmmoModType.Incendiary:
                        IncendiaryProcCount++;
                        ExecuteIncendiary(target, baseDamage, in spec);
                        break;

                    case AmmoModType.CryoSlow:
                        CryoSlowProcCount++;
                        ExecuteCryoSlow(target, in spec);
                        break;

                    case AmmoModType.ArcChain:
                        ArcChainProcCount++;
                        ExecuteArcChain(target, in spec);
                        break;

                    case AmmoModType.ArmorShred:
                        ArmorShredProcCount++;
                        ExecuteArmorShred(target, baseDamage, in spec);
                        break;
                }
            }
        }

        private void ExecuteIncendiary(CoopZombieAgent primaryTarget, float baseDamage, in AmmoModSpec spec)
        {
            float burnDps = Mathf.Max(1f, baseDamage * spec.PrimaryValue);
            if (!primaryTarget.IsDead)
                primaryTarget.ApplyIncendiaryBurn(burnDps, spec.DurationSeconds, _owner);

            int spreadCount = CollectNearestAliveNeighbors(
                primaryTarget,
                primaryTarget.transform.position,
                spec.RadiusMeters,
                spec.SecondaryTargets);

            for (int i = 0; i < spreadCount; i++)
            {
                CoopZombieAgent neighbor = _neighborScratch[i];
                _neighborScratch[i] = null;
                if (neighbor != null && !neighbor.IsDead)
                {
                    neighbor.ApplyIncendiaryBurn(burnDps, spec.DurationSeconds, _owner);
                    _vfxPool?.SpawnAmmoModProcVfx(AmmoModType.Incendiary, neighbor.BodyWorldCenter);
                }
            }
        }

        private void ExecuteCryoSlow(CoopZombieAgent primaryTarget, in AmmoModSpec spec)
        {
            if (!primaryTarget.IsDead)
                primaryTarget.ApplyCryoChill(spec.DurationSeconds, spec.PrimaryValue);
        }

        private void ExecuteArcChain(CoopZombieAgent primaryTarget, in AmmoModSpec spec)
        {
            Vector3 anchorPos = primaryTarget.BodyWorldCenter;
            int bonusDmg = Mathf.Max(1, Mathf.RoundToInt(spec.PrimaryValue));

            int chainCount = CollectNearestAliveNeighbors(
                primaryTarget,
                primaryTarget.transform.position,
                spec.RadiusMeters,
                spec.SecondaryTargets);

            if (!primaryTarget.IsDead)
                primaryTarget.ApplyArcChainStun(spec.DurationSeconds, bonusDmg, _owner);

            Vector3 prevPos = anchorPos;
            for (int i = 0; i < chainCount; i++)
            {
                CoopZombieAgent chained = _neighborScratch[i];
                _neighborScratch[i] = null;
                if (chained == null || chained.IsDead)
                    continue;

                Vector3 nextPos = chained.BodyWorldCenter;
                _vfxPool?.SpawnArcChainBeam(prevPos, nextPos);
                _vfxPool?.SpawnAmmoModProcVfx(AmmoModType.ArcChain, nextPos);
                chained.ApplyArcChainStun(spec.DurationSeconds, bonusDmg, _owner);
                prevPos = nextPos;
            }
        }

        private void ExecuteArmorShred(CoopZombieAgent primaryTarget, float baseDamage, in AmmoModSpec spec)
        {
            if (primaryTarget.IsDead)
                return;

            if (primaryTarget.Archetype == ZombieArchetype.ArmoredRiot)
                primaryTarget.ApplyPermanentArmorShatter();
            else if (primaryTarget.Archetype == ZombieArchetype.SignalHusk)
            {
                int bonusDmg = Mathf.Max(1, Mathf.RoundToInt(baseDamage * (spec.PrimaryValue - 1.0f)));
                primaryTarget.ApplyAmmoModBonusDamage(bonusDmg, _owner);
            }
        }

        private int CollectNearestAliveNeighbors(
            CoopZombieAgent exclude,
            Vector3 origin,
            float radiusMeters,
            int maxCount)
        {
            for (int i = 0; i < _neighborScratch.Length; i++)
            {
                _neighborScratch[i] = null;
                _neighborDistSqScratch[i] = float.MaxValue;
            }

            if (_match == null || maxCount <= 0 || radiusMeters <= 0f)
                return 0;

            int cap = Mathf.Min(maxCount, _neighborScratch.Length);
            IReadOnlyList<CoopZombieAgent> agents = _match.ActiveAgents;
            if (agents == null || agents.Count == 0)
                return 0;

            float radiusSq = radiusMeters * radiusMeters;
            int found = 0;

            for (int i = 0; i < agents.Count; i++)
            {
                CoopZombieAgent candidate = agents[i];
                if (candidate == null || candidate.IsDead || ReferenceEquals(candidate, exclude))
                    continue;

                Vector3 delta = candidate.transform.position - origin;
                float distSq = delta.x * delta.x + delta.y * delta.y + delta.z * delta.z;
                if (distSq > radiusSq)
                    continue;

                int insertAt = -1;
                if (found < cap)
                {
                    insertAt = found++;
                }
                else
                {
                    float worstDist = -1f;
                    int worstIdx = -1;
                    for (int j = 0; j < cap; j++)
                    {
                        if (_neighborDistSqScratch[j] > worstDist)
                        {
                            worstDist = _neighborDistSqScratch[j];
                            worstIdx = j;
                        }
                    }
                    if (distSq < worstDist)
                        insertAt = worstIdx;
                }

                if (insertAt >= 0)
                {
                    _neighborScratch[insertAt] = candidate;
                    _neighborDistSqScratch[insertAt] = distSq;
                }
            }

            return found;
        }

        private void CacheReferences()
        {
            if (_owner == null)
                _owner = GetComponent<CoopPlayerController>();
            if (_match == null)
                _match = CoopZombieMatchController.Instance;
            if (_vfxPool == null)
                _vfxPool = GetComponent<CoopVfxPoolManager>() ?? FindAnyObjectByType<CoopVfxPoolManager>();
            if (_audioDirector == null)
                _audioDirector = GetComponent<CoopPriorityAudioDirector>() ?? FindAnyObjectByType<CoopPriorityAudioDirector>();
        }
    }
}
