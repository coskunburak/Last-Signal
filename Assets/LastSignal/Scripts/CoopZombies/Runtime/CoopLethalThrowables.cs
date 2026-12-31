using System.Collections.Generic;
using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using Unity.Profiling;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Pooled Frag Grenade (3.0s fuse, 5.5m blast, 260+ wave-scaled damage, leg-dismemberment Crawler priority).
    /// Zero friendly fire (D-005), zero steady-state GC allocations.
    /// </summary>
    public sealed class CoopFragGrenadeThrowable : MonoBehaviour
    {
        private static readonly ProfilerMarker FragMarker = new ProfilerMarker("LastSignal.Combat.FragGrenade");
        private const int SolidWorldMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
        private const int LiveBlastMask = SolidWorldMask & ~(1 << CoopZombieRagdollBuilder.ZombieRagdollLayer);
        private const float BallisticGravity = -20f;
        private const int MaxBounces = 3;

        private readonly RaycastHit[] _rayHits = new RaycastHit[8];
        private readonly RaycastHit[] _losHits = new RaycastHit[16];
        private readonly Collider[] _blastHits = new Collider[256];
        private readonly int[] _damagedIds = new int[256];

        private Vector3 _velocity;
        private CoopZombieMatchController _match;
        private CoopPolygonThemeCatalog _catalog;
        private CoopPriorityAudioDirector _audioDirector;
        private CoopVfxPoolManager _vfxPool;
        private CoopPlayerController _thrower;
        private int _hitRegionLayer = 8;
        private float _fuseRemaining;
        private int _bounceCount;
        private bool _settled;
        private int _lastManualStepFrame = -1;

        public bool HasDetonated { get; private set; }
        public float FuseRemainingSeconds => _fuseRemaining;
        public int LastBlastHitCount { get; private set; }

        private void Awake()
        {
            int layer = LayerMask.NameToLayer("EnemyHitRegion");
            _hitRegionLayer = layer >= 0 ? layer : 8;
        }

        public void Launch(
            Vector3 origin,
            Vector3 velocity,
            CoopZombieMatchController match,
            CoopPolygonThemeCatalog catalog,
            CoopPriorityAudioDirector audioDirector,
            CoopVfxPoolManager vfxPool,
            CoopPlayerController thrower)
        {
            transform.SetPositionAndRotation(origin, Quaternion.identity);
            _velocity = velocity;
            _match = match;
            _catalog = catalog;
            _audioDirector = audioDirector;
            _vfxPool = vfxPool;
            _thrower = thrower;

            _fuseRemaining = BalanceCatalog.FragFuseSeconds;
            _bounceCount = 0;
            _settled = velocity.sqrMagnitude <= 0.0001f;
            HasDetonated = false;
            LastBlastHitCount = 0;
            _lastManualStepFrame = -1;

            EnsureVisual();
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);
            _audioDirector?.PlayNoiseDecoyPinPull(origin);
        }

        public void ForceCancelAndRecycle()
        {
            HasDetonated = true;
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public void StepForTest(float dt)
        {
            _lastManualStepFrame = Time.frameCount;
            StepInternal(dt);
        }

        private void Update()
        {
            if (_lastManualStepFrame == Time.frameCount)
                return;
            StepInternal(Mathf.Min(Time.deltaTime, 0.1f));
        }

        private void StepInternal(float dt)
        {
            if (HasDetonated || float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            using (FragMarker.Auto())
            {
                if (!_settled)
                    StepFlight(dt);

                _fuseRemaining -= dt;
                if (_fuseRemaining <= 0f)
                    Detonate();
            }
        }

        private void StepFlight(float dt)
        {
            _velocity.y += BallisticGravity * dt;
            Vector3 pos = transform.position;
            Vector3 disp = _velocity * dt;
            float dist = disp.magnitude;

            if (dist > 0.0001f)
            {
                int count = Physics.RaycastNonAlloc(pos, disp / dist, _rayHits, dist + 0.08f, SolidWorldMask, QueryTriggerInteraction.Ignore);
                float bestDist = float.MaxValue;
                RaycastHit bestHit = default;
                bool found = false;

                for (int i = 0; i < count; i++)
                {
                    Collider col = _rayHits[i].collider;
                    if (col == null || col.isTrigger || col.transform.root == transform.root)
                        continue;
                    if (col.gameObject.layer == 2 || col.gameObject.layer == CoopWeaponViewModelRig.ViewModelLayer || col.gameObject.layer == _hitRegionLayer)
                        continue;
                    if (col.GetComponentInParent<CoopPlayerController>() != null || col.GetComponentInParent<CoopZombieAgent>() != null)
                        continue;
                    if (_rayHits[i].distance < bestDist)
                    {
                        bestDist = _rayHits[i].distance;
                        bestHit = _rayHits[i];
                        found = true;
                    }
                }

                if (found)
                {
                    if (_bounceCount < MaxBounces && (_velocity.sqrMagnitude > 4f || bestHit.normal.y < 0.55f))
                    {
                        _velocity = Vector3.Reflect(_velocity, bestHit.normal) * 0.42f;
                        transform.position = bestHit.point + bestHit.normal * 0.08f;
                        _bounceCount++;
                        _audioDirector?.PlayNoiseDecoyImpact(transform.position);
                        return;
                    }

                    transform.position = bestHit.point + bestHit.normal * 0.08f;
                    _velocity = Vector3.zero;
                    _settled = true;
                    return;
                }
            }

            Vector3 next = pos + disp;
            if (next.y <= 0.06f)
            {
                next.y = 0.06f;
                if (_bounceCount < MaxBounces && Mathf.Abs(_velocity.y) > 2.2f)
                {
                    _velocity.y = Mathf.Abs(_velocity.y) * 0.35f;
                    _velocity.x *= 0.55f;
                    _velocity.z *= 0.55f;
                    _bounceCount++;
                    transform.position = next;
                    return;
                }
                _velocity = Vector3.zero;
                _settled = true;
            }
            transform.position = next;
        }

        private void Detonate()
        {
            if (HasDetonated)
                return;

            HasDetonated = true;
            Vector3 center = transform.position;
            float radius = BalanceCatalog.FragBlastRadiusMeters;
            int wave = _match != null ? Mathf.Max(1, _match.CurrentWave) : 1;
            int centerDmg = BalanceCatalog.ComputeScaledFragDamage(wave);

            _vfxPool?.SpawnExplosionBurst(center, radius);
            _audioDirector?.PlayNoiseDecoyDetonation(center);

            int damagedCount = 0;
            HitFeedbackTier bestTier = HitFeedbackTier.None;
            bool anyKillOrDismember = false;

            Camera localCam = _thrower != null && _thrower.IsLocalShooterOwner && _thrower.ViewCamera != null
                ? _thrower.ViewCamera
                : Camera.main;
            float closestZombieCamDist = float.MaxValue;
            Vector3 closestBlastZombiePos = center;
            bool hasClosestZombie = false;

            if (_match != null && _match.ActiveAgents != null)
            {
                IReadOnlyList<CoopZombieAgent> activeAgents = _match.ActiveAgents;
                for (int i = activeAgents.Count - 1; i >= 0; i--)
                {
                    TryBlastCandidate(
                        activeAgents[i],
                        center,
                        radius,
                        wave,
                        centerDmg,
                        localCam,
                        ref damagedCount,
                        ref bestTier,
                        ref anyKillOrDismember,
                        ref closestZombieCamDist,
                        ref closestBlastZombiePos,
                        ref hasClosestZombie);
                }
            }

            int hitCount = Physics.OverlapSphereNonAlloc(center, radius, _blastHits, LiveBlastMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _blastHits[i];
                if (col == null)
                    continue;
                TryBlastCandidate(
                    col.GetComponentInParent<CoopZombieAgent>(),
                    center,
                    radius,
                    wave,
                    centerDmg,
                    localCam,
                    ref damagedCount,
                    ref bestTier,
                    ref anyKillOrDismember,
                    ref closestZombieCamDist,
                    ref closestBlastZombiePos,
                    ref hasClosestZombie);
            }

            // Secondary blast wave throws resting ragdoll corpses and severed limb chunks airborne
            CoopZombieDeathCorpsePool.Instance?.ApplyBlastToActiveRagdolls(
                center,
                radius,
                ExplosivePhysicsDomain.CorpseSecondaryLaunchCapMps);
            CoopSeveredLimbPool.Instance?.ApplyExplosionImpulse(
                center,
                radius,
                ExplosivePhysicsDomain.CorpseSecondaryLaunchCapMps);

            if (damagedCount > 0 && bestTier != HitFeedbackTier.None)
                _thrower?.NotifyExternalHitConfirmed(bestTier, anyKillOrDismember);

            if (anyKillOrDismember && hasClosestZombie && !CoopGoreSettings.ReducedGoreEnabled && CoopLensBloodSplatterHud.ActiveInstance != null)
            {
                if (closestZombieCamDist < VisceralBloodPersistenceDomain.LensMaxTriggerDistanceMeters)
                {
                    float horizBias = 0f;
                    Vector3 toBlast = closestBlastZombiePos - localCam.transform.position;
                    if (toBlast.sqrMagnitude > 0.0001f)
                        horizBias = Mathf.Clamp(Vector3.Dot(localCam.transform.right, toBlast.normalized), -1f, 1f);

                    CoopLensBloodSplatterHud.ActiveInstance.TriggerVisceralEvent(
                        BloodSplatterEventKind.ExplosiveOverkill,
                        closestZombieCamDist,
                        horizBias);
                }
            }

            LastBlastHitCount = damagedCount;
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        private void TryBlastCandidate(
            CoopZombieAgent agent,
            Vector3 center,
            float radius,
            int wave,
            int centerDmg,
            Camera localCam,
            ref int damagedCount,
            ref HitFeedbackTier bestTier,
            ref bool anyKillOrDismember,
            ref float closestZombieCamDist,
            ref Vector3 closestBlastZombiePos,
            ref bool hasClosestZombie)
        {
            if (agent == null || agent.IsDead)
                return;

            int key = agent.EntityId != 0 ? agent.EntityId : RuntimeHelpers.GetHashCode(agent);
            if (ContainsId(damagedCount, key))
                return;

            Vector3 targetPos = agent.BodyWorldCenter;
            float dist = Vector3.Distance(center, targetPos);
            if (dist > radius)
                return;

            if (IsBlastOccluded(center, targetPos, agent.transform))
                return;

            if (damagedCount < _damagedIds.Length)
                _damagedIds[damagedCount++] = key;

            if (localCam != null)
            {
                float zombieCamDist = Vector3.Distance(localCam.transform.position, targetPos);
                if (zombieCamDist < closestZombieCamDist)
                {
                    closestZombieCamDist = zombieCamDist;
                    closestBlastZombiePos = targetPos;
                    hasClosestZombie = true;
                }
            }

            uint blastSeed = unchecked((uint)RuntimeHelpers.GetHashCode(this) ^ (uint)(key * 19349663) ^ (uint)(wave * 73856093));
            ZombieBlastEvaluation blastEval = ExplosivePhysicsDomain.EvaluateZombieBlast(
                new Float3(agent.transform.position.x, agent.transform.position.y, agent.transform.position.z),
                1.75f,
                new Float3(center.x, center.y, center.z),
                centerDmg,
                radius,
                ExplosivePhysicsDomain.DefaultFragMaxLaunchSpeedMps,
                blastSeed);

            agent.ApplyExplosiveBlastDamage(in blastEval, center, _thrower, 0, out bool limbSevered, out bool killed);
            Vector3 dir = (targetPos - center).sqrMagnitude > 0.0001f ? (targetPos - center).normalized : Vector3.up;
            bool killOrSever = killed || limbSevered;
            if (killOrSever) anyKillOrDismember = true;
            HitZoneKind feedbackZone = blastEval.PrimaryStruckZone == LimbZone.Head ? HitZoneKind.Head : HitZoneKind.LeftLeg;
            HitFeedbackTier tier = HitFeedbackTierResolver.Resolve(true, killOrSever, feedbackZone, blastEval.PrimaryStruckZone == LimbZone.Head);
            if (tier > bestTier) bestTier = tier;

            if (!CoopGoreSettings.ReducedGoreEnabled)
            {
                _vfxPool?.SpawnDismembermentBloodFountain(targetPos, dir, isHeadPop: killed);
                CoopArterialSprayPool.EnsureInstance().SpawnBallisticSprayBurst(
                    targetPos,
                    dir,
                    killed ? 12 : 6,
                    isCriticalOrSever: killed,
                    holdSec: VisceralBloodPersistenceDomain.ExplosiveFloorHoldSec,
                    fadeSec: VisceralBloodPersistenceDomain.ExplosiveFloorFadeSec);
                CoopExpandingBloodDecalPool.EnsureInstance().ScheduleBallisticBloodSpray(
                    targetPos,
                    dir * 8.5f + Vector3.up * 1.4f,
                    rayCount: killed ? 4 : 2,
                    severity01: killed ? 1.0f : 0.72f,
                    holdDurationSec: VisceralBloodPersistenceDomain.ExplosiveFloorHoldSec,
                    fadeDurationSec: VisceralBloodPersistenceDomain.ExplosiveFloorFadeSec);
            }
        }

        private bool IsBlastOccluded(Vector3 origin, Vector3 targetPos, Transform agentRoot)
        {
            Vector3 delta = targetPos - origin;
            float dist = delta.magnitude;
            if (dist <= 0.15f)
                return false;

            int hits = Physics.RaycastNonAlloc(origin + Vector3.up * 0.15f, delta / dist, _losHits, dist, LiveBlastMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                Collider c = _losHits[i].collider;
                if (c == null || c.transform.root == transform.root)
                    continue;
                if (c.transform == agentRoot || c.transform.IsChildOf(agentRoot))
                    continue;
                if (c.GetComponentInParent<CoopZombieAgent>() != null || c.GetComponentInParent<CoopPlayerController>() != null)
                    continue;
                if (_losHits[i].distance < dist - 0.15f)
                    return true;
            }
            return false;
        }

        private bool ContainsId(int count, int id)
        {
            for (int i = 0; i < count; i++)
            {
                if (_damagedIds[i] == id)
                    return true;
            }
            return false;
        }

        private void EnsureVisual()
        {
            if (transform.childCount > 0)
                return;

            GameObject prefab = _catalog != null ? _catalog.FragGrenadePrefab : null;
            if (prefab != null)
            {
                var inst = Instantiate(prefab, transform, false);
                inst.transform.localPosition = Vector3.zero;
                inst.layer = 2;
                var col = inst.GetComponent<Collider>();
                if (col != null) col.enabled = false;
                return;
            }

            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "FragMesh";
            body.layer = 2;
            body.transform.SetParent(transform, false);
            body.transform.localScale = new Vector3(0.14f, 0.16f, 0.14f);
            var c = body.GetComponent<Collider>();
            if (c != null) Destroy(c);
            if (_catalog != null)
                body.GetComponent<Renderer>().sharedMaterial = _catalog.CreateRuntimeLitMaterial(new Color(0.22f, 0.30f, 0.20f), 0.25f);
        }
    }

    /// <summary>
    /// Pooled Molotov Cocktail (shatters on impact into a 4.0m, 7.0s fire pool dealing 45 DPS with zero friendly fire).
    /// </summary>
    public sealed class CoopMolotovThrowable : MonoBehaviour
    {
        private static readonly ProfilerMarker MolotovMarker = new ProfilerMarker("LastSignal.Combat.MolotovPool");
        private const int SolidWorldMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

        private readonly RaycastHit[] _rayHits = new RaycastHit[8];
        private readonly CoopZombieAgent[] _scratchTargets = new CoopZombieAgent[40];

        private Vector3 _velocity;
        private CoopZombieMatchController _match;
        private CoopPolygonThemeCatalog _catalog;
        private CoopPriorityAudioDirector _audioDirector;
        private CoopVfxPoolManager _vfxPool;
        private CoopPlayerController _thrower;
        private GameObject _bottleVisual;
        private GameObject _firePoolVisual;
        private Material _runtimePoolMat;
        private Light _fireLight;
        private float _burnTickAccumulator;
        private float _dpsAccumulator;
        private int _lastManualStepFrame = -1;

        public bool HasShattered { get; private set; }
        public float PoolRemainingSeconds { get; private set; }
        public bool IsPoolActive => HasShattered && PoolRemainingSeconds > 0f;

        public void Launch(
            Vector3 origin,
            Vector3 velocity,
            CoopZombieMatchController match,
            CoopPolygonThemeCatalog catalog,
            CoopPriorityAudioDirector audioDirector,
            CoopVfxPoolManager vfxPool,
            CoopPlayerController thrower)
        {
            transform.SetPositionAndRotation(origin, Quaternion.identity);
            _velocity = velocity;
            _match = match;
            _catalog = catalog;
            _audioDirector = audioDirector;
            _vfxPool = vfxPool;
            _thrower = thrower;

            HasShattered = false;
            PoolRemainingSeconds = 0f;
            _burnTickAccumulator = 0f;
            _dpsAccumulator = 0f;
            _lastManualStepFrame = -1;

            EnsureVisuals();
            if (_bottleVisual != null) _bottleVisual.SetActive(true);
            if (_firePoolVisual != null) _firePoolVisual.SetActive(false);
            if (_fireLight != null) _fireLight.enabled = false;
            if (!gameObject.activeSelf) gameObject.SetActive(true);

            if (velocity.sqrMagnitude <= 0.0001f)
                ShatterAt(origin);
        }

        public void ForceCancelAndRecycle()
        {
            PoolRemainingSeconds = 0f;
            if (_bottleVisual != null) _bottleVisual.SetActive(false);
            if (_firePoolVisual != null) _firePoolVisual.SetActive(false);
            if (_fireLight != null) _fireLight.enabled = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_runtimePoolMat != null)
            {
                if (Application.isPlaying) Destroy(_runtimePoolMat);
                else DestroyImmediate(_runtimePoolMat);
                _runtimePoolMat = null;
            }
        }

        public void StepForTest(float dt)
        {
            _lastManualStepFrame = Time.frameCount;
            StepInternal(dt);
        }

        private void Update()
        {
            if (_lastManualStepFrame == Time.frameCount)
                return;
            StepInternal(Mathf.Min(Time.deltaTime, 0.1f));
        }

        private void StepInternal(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            using (MolotovMarker.Auto())
            {
                if (!HasShattered)
                {
                    StepFlight(dt);
                    return;
                }

                PoolRemainingSeconds -= dt;
                if (PoolRemainingSeconds <= 0f)
                {
                    ForceCancelAndRecycle();
                    return;
                }

                if (_fireLight != null)
                    _fireLight.intensity = 3.2f + Mathf.Sin(Time.time * 18f) * 0.65f;

                _burnTickAccumulator += dt;
                const float tickInterval = 0.25f;
                if (_burnTickAccumulator >= tickInterval)
                {
                    _burnTickAccumulator -= tickInterval;
                    ApplyFirePoolDamage(tickInterval);
                }
            }
        }

        private void StepFlight(float dt)
        {
            _velocity.y += -20f * dt;
            Vector3 pos = transform.position;
            Vector3 disp = _velocity * dt;
            float dist = disp.magnitude;

            if (dist > 0.0001f)
            {
                int count = Physics.RaycastNonAlloc(pos, disp / dist, _rayHits, dist + 0.08f, SolidWorldMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Collider col = _rayHits[i].collider;
                    if (col == null || col.isTrigger || col.transform.root == transform.root)
                        continue;
                    if (col.gameObject.layer == 2 || col.gameObject.layer == CoopWeaponViewModelRig.ViewModelLayer)
                        continue;
                    if (col.GetComponentInParent<CoopPlayerController>() != null)
                        continue;

                    ShatterAt(_rayHits[i].point + Vector3.up * 0.04f);
                    return;
                }
            }

            Vector3 next = pos + disp;
            if (next.y <= 0.05f)
            {
                next.y = 0.05f;
                ShatterAt(next);
                return;
            }
            transform.position = next;
        }

        private void ShatterAt(Vector3 point)
        {
            HasShattered = true;
            PoolRemainingSeconds = BalanceCatalog.MolotovDurationSeconds;
            _dpsAccumulator = 0f;
            transform.position = point;
            EnsureVisuals();
            if (_bottleVisual != null) _bottleVisual.SetActive(false);
            if (_firePoolVisual != null) _firePoolVisual.SetActive(true);
            if (_fireLight != null) _fireLight.enabled = true;

            _vfxPool?.SpawnAmmoModProcVfx(AmmoModType.Incendiary, point + Vector3.up * 0.2f);
            _audioDirector?.PlayMolotovShatter(point);
        }

        private void ApplyFirePoolDamage(float tickInterval)
        {
            if (_match == null)
                return;

            IReadOnlyList<CoopZombieAgent> agents = _match.ActiveAgents;
            if (agents == null || agents.Count == 0)
                return;

            float radiusSq = BalanceCatalog.MolotovRadiusMeters * BalanceCatalog.MolotovRadiusMeters;
            Vector3 center = transform.position;
            _dpsAccumulator += BalanceCatalog.MolotovDps * tickInterval;
            int dmgPerTick = Mathf.FloorToInt(_dpsAccumulator);
            _dpsAccumulator -= dmgPerTick;
            if (dmgPerTick <= 0)
                return;

            int copyCount = Mathf.Min(agents.Count, _scratchTargets.Length);
            for (int i = 0; i < copyCount; i++)
                _scratchTargets[i] = agents[i];

            for (int i = 0; i < copyCount; i++)
            {
                CoopZombieAgent agent = _scratchTargets[i];
                _scratchTargets[i] = null;
                if (agent == null || agent.IsDead)
                    continue;

                Vector3 delta = agent.transform.position - center;
                delta.y = 0f;
                if (delta.sqrMagnitude > radiusSq)
                    continue;

                if (!agent.ApplyDamage(dmgPerTick, HitZoneKind.Torso, isHeadshot: false, AmmoModType.None, _thrower))
                    agent.ApplyIncendiaryBurn(BalanceCatalog.MolotovDps * 0.35f, 1.5f, _thrower);
            }
        }

        private void EnsureVisuals()
        {
            if (_firePoolVisual != null)
                return;

            GameObject prefab = _catalog != null ? _catalog.MolotovPrefab : null;
            if (prefab != null)
            {
                _bottleVisual = Instantiate(prefab, transform, false);
                _bottleVisual.layer = 2;
                var col = _bottleVisual.GetComponent<Collider>();
                if (col != null) col.enabled = false;
            }

            var poolGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            poolGo.name = "MolotovFirePool";
            poolGo.layer = 2;
            poolGo.transform.SetParent(transform, false);
            poolGo.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            poolGo.transform.localScale = new Vector3(BalanceCatalog.MolotovRadiusMeters * 2f, 0.02f, BalanceCatalog.MolotovRadiusMeters * 2f);
            var colPool = poolGo.GetComponent<Collider>();
            if (colPool != null) Destroy(colPool);

            if (_catalog != null)
            {
                _runtimePoolMat = _catalog.CreateRuntimeLitMaterial(
                    new Color(0.95f, 0.36f, 0.08f, 0.85f),
                    0.15f,
                    new Color(1.0f, 0.42f, 0.06f) * 1.4f);
                poolGo.GetComponent<Renderer>().sharedMaterial = _runtimePoolMat;
            }

            var lightGo = new GameObject("MolotovLight");
            lightGo.transform.SetParent(poolGo.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            _fireLight = lightGo.AddComponent<Light>();
            _fireLight.type = LightType.Point;
            _fireLight.color = new Color(1.0f, 0.46f, 0.12f);
            _fireLight.range = 8.0f;
            _fireLight.intensity = 3.2f;
            _fireLight.enabled = false;

            poolGo.SetActive(false);
            _firePoolVisual = poolGo;
        }
    }
}
