using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEngine;

namespace LastSignal.CoopZombies.Bridge
{
    public readonly struct BallisticHitResult
    {
        public readonly bool Hit;
        public readonly int ZombieEntityId;
        public readonly bool IsHeadshot;
        public readonly bool IsArmorDeflect;
        public readonly bool Killed;
        public readonly float DistanceMeters;
        public readonly bool IsPenetrated;
        public readonly Vector3 Point;
        public readonly Vector3 Normal;
        public readonly HitZoneKind HitZone;
        public readonly bool IsEnvironmentHit;
        public readonly bool Dismembered;
        public readonly bool HeadPopped;

        public BallisticHitResult(
            bool hit,
            int zombieEntityId,
            bool isHeadshot,
            bool isArmorDeflect,
            bool killed,
            float distanceMeters,
            bool isPenetrated,
            Vector3 point,
            Vector3 normal)
            : this(
                hit,
                zombieEntityId,
                isHeadshot,
                isArmorDeflect,
                killed,
                distanceMeters,
                isPenetrated,
                point,
                normal,
                isHeadshot ? HitZoneKind.Head : (isArmorDeflect ? HitZoneKind.ArmorVest : HitZoneKind.Torso),
                isEnvironmentHit: false,
                dismembered: false,
                headPopped: false)
        {
        }

        public BallisticHitResult(
            bool hit,
            int zombieEntityId,
            bool isHeadshot,
            bool isArmorDeflect,
            bool killed,
            float distanceMeters,
            bool isPenetrated,
            Vector3 point,
            Vector3 normal,
            HitZoneKind hitZone,
            bool isEnvironmentHit)
            : this(
                hit,
                zombieEntityId,
                isHeadshot,
                isArmorDeflect,
                killed,
                distanceMeters,
                isPenetrated,
                point,
                normal,
                hitZone,
                isEnvironmentHit,
                dismembered: false,
                headPopped: false)
        {
        }

        public BallisticHitResult(
            bool hit,
            int zombieEntityId,
            bool isHeadshot,
            bool isArmorDeflect,
            bool killed,
            float distanceMeters,
            bool isPenetrated,
            Vector3 point,
            Vector3 normal,
            HitZoneKind hitZone,
            bool isEnvironmentHit,
            bool dismembered,
            bool headPopped)
        {
            Hit = hit;
            ZombieEntityId = zombieEntityId;
            IsHeadshot = isHeadshot;
            IsArmorDeflect = isArmorDeflect;
            Killed = killed;
            DistanceMeters = distanceMeters;
            IsPenetrated = isPenetrated;
            Point = point;
            Normal = normal;
            HitZone = hitZone;
            IsEnvironmentHit = isEnvironmentHit;
            Dismembered = dismembered;
            HeadPopped = headPopped;
        }
    }

    /// <summary>
    /// Zero-steady-state-GC dual-raycast ballistics resolver (0.45 m Swarm Grace + penetration + deterministic spread).
    /// </summary>
    public sealed class CoopBallisticsResolver
    {
        public const float SwarmGraceDistance = 0.45f;
        public const int DefaultSafeHitMask = ~(1 << 2) & ~(1 << 29);

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];
        private readonly int[] _hitEntityIds = new int[8];
        private readonly BallisticHitResult[] _pelletResults = new BallisticHitResult[16];

        public Vector3 LastShotEndPoint { get; private set; }
        public Vector3 LastShotEndNormal { get; private set; }
        public bool LastShotHitEnvironment { get; private set; }

        public BallisticHitResult GetResult(int index)
        {
            if ((uint)index >= (uint)_pelletResults.Length)
                return default;
            return _pelletResults[index];
        }

        public void ResolveShot(
            uint shotId,
            Vector3 eyeOrigin,
            Vector3 eyeDirection,
            WeaponBallisticsSpec spec,
            OverclockTier overclockTier,
            bool isAiming,
            bool hasDeadEye,
            int layerMask,
            int totalDamage,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            GameObject instigator,
            out int hitCount)
        {
            ResolveShot(
                shotId,
                eyeOrigin,
                eyeDirection,
                spec,
                overclockTier,
                isAiming,
                hasDeadEye,
                layerMask,
                totalDamage,
                totalDamage,
                ammoMod,
                attacker,
                instigator,
                out hitCount);
        }

        public void ResolveShot(
            uint shotId,
            Vector3 eyeOrigin,
            Vector3 eyeDirection,
            WeaponBallisticsSpec spec,
            OverclockTier overclockTier,
            bool isAiming,
            bool hasDeadEye,
            int layerMask,
            int bodyDamage,
            int headshotDamage,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            GameObject instigator,
            out int hitCount)
        {
            hitCount = 0;

            Vector3 forward = eyeDirection.sqrMagnitude > 0.000001f ? eyeDirection.normalized : Vector3.forward;
            BuildBasis(forward, out Vector3 right, out Vector3 up);

            LastShotHitEnvironment = false;
            LastShotEndPoint = eyeOrigin + forward * spec.MaxRangeMeters;
            LastShotEndNormal = -forward;

            int pellets = spec.PelletCount > 0 ? spec.PelletCount : 1;
            int perPelletBodyDamage = Mathf.Max(1, bodyDamage / pellets);
            int perPelletHeadDamage = Mathf.Max(1, headshotDamage / pellets);
            float spreadDeg = spec.GetEffectiveSpreadDegrees(isAiming, hasDeadEye);
            int maxPenetration = spec.GetEffectivePenetration(overclockTier);
            int maxTargetsPerPellet = Mathf.Min(_hitEntityIds.Length, 1 + Mathf.Max(0, maxPenetration));
            int mask = layerMask == 0 ? DefaultSafeHitMask : layerMask;

            for (int p = 0; p < pellets; p++)
            {
                Vector3 pelletDir = forward;
                if (spreadDeg > 0f)
                {
                    DeterministicBallisticsPrng.ComputePelletSpreadRadians(
                        shotId, p, spreadDeg, out float yawRad, out float pitchRad);
                    pelletDir = (forward + right * yawRad + up * pitchRad).normalized;
                }

                ResolveSinglePellet(
                    shotId,
                    eyeOrigin,
                    pelletDir,
                    spec.MaxRangeMeters,
                    mask,
                    perPelletBodyDamage,
                    perPelletHeadDamage,
                    ammoMod,
                    attacker,
                    instigator,
                    maxTargetsPerPellet,
                    ref hitCount);
            }
        }

        private void ResolveSinglePellet(
            uint shotId,
            Vector3 eyeOrigin,
            Vector3 pelletDir,
            float maxRangeMeters,
            int mask,
            int perPelletBodyDamage,
            int perPelletHeadDamage,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            GameObject instigator,
            int maxTargetsPerPellet,
            ref int totalHitCount)
        {
            int recordedEntityCount = 0;

            // Pass 1: 0.0 m .. 0.45 m Swarm Grace eye-origin check (prevents wall-clip misses in tight swarms).
            int graceRawCount = Physics.RaycastNonAlloc(
                eyeOrigin, pelletDir, _hitBuffer, SwarmGraceDistance, mask, QueryTriggerInteraction.Ignore);

            if (graceRawCount > 0)
            {
                SortHitsByDistance(_hitBuffer, graceRawCount);
                for (int i = 0; i < graceRawCount; i++)
                {
                    RaycastHit hit = _hitBuffer[i];
                    if (IsSelfCollider(hit.collider, instigator))
                        continue;

                    if (TryDispatchDamageableHit(
                        shotId,
                        eyeOrigin,
                        pelletDir,
                        hit,
                        perPelletBodyDamage,
                        perPelletHeadDamage,
                        ammoMod,
                        attacker,
                        instigator,
                        isPenetrated: false,
                        ref recordedEntityCount,
                        out BallisticHitResult graceResult))
                    {
                        if (graceResult.Hit)
                        {
                            RecordPelletResult(graceResult, ref totalHitCount);
                            if (!LastShotHitEnvironment)
                            {
                                LastShotEndPoint = graceResult.Point;
                                LastShotEndNormal = graceResult.Normal;
                            }
                        }
                        if (recordedEntityCount >= maxTargetsPerPellet)
                            return;
                        break;
                    }
                }
            }

            // Pass 2: Full ballistic ray (0.0 m .. MaxRangeMeters), respecting solid geometry & penetration budget.
            int fullRawCount = Physics.RaycastNonAlloc(
                eyeOrigin, pelletDir, _hitBuffer, maxRangeMeters, mask, QueryTriggerInteraction.Ignore);

            if (fullRawCount <= 0)
                return;

            SortHitsByDistance(_hitBuffer, fullRawCount);

            for (int i = 0; i < fullRawCount; i++)
            {
                RaycastHit hit = _hitBuffer[i];
                if (IsSelfCollider(hit.collider, instigator))
                    continue;

                bool isPenetrated = recordedEntityCount > 0;
                if (TryDispatchDamageableHit(
                    shotId,
                    eyeOrigin,
                    pelletDir,
                    hit,
                    perPelletBodyDamage,
                    perPelletHeadDamage,
                    ammoMod,
                    attacker,
                    instigator,
                    isPenetrated,
                    ref recordedEntityCount,
                    out BallisticHitResult result))
                {
                    if (result.Hit)
                    {
                        RecordPelletResult(result, ref totalHitCount);
                        if (!LastShotHitEnvironment)
                        {
                            LastShotEndPoint = result.Point;
                            LastShotEndNormal = result.Normal;
                        }
                        if (recordedEntityCount >= maxTargetsPerPellet)
                            return;
                    }
                    continue;
                }

                // Hit solid non-damageable geometry. Ignore geometry closer than Swarm Grace if Pass 1 already hit a close zombie.
                if (recordedEntityCount > 0 && hit.distance <= SwarmGraceDistance)
                    continue;

                LastShotEndPoint = hit.point;
                LastShotEndNormal = hit.normal;
                LastShotHitEnvironment = true;
                break;
            }
        }

        private bool TryDispatchDamageableHit(
            uint shotId,
            Vector3 eyeOrigin,
            Vector3 pelletDir,
            RaycastHit hit,
            int perPelletBodyDamage,
            int perPelletHeadDamage,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            GameObject instigator,
            bool isPenetrated,
            ref int recordedEntityCount,
            out BallisticHitResult result)
        {
            result = default;
            if (hit.collider == null)
                return false;

            if (hit.collider.TryGetComponent<CoopZombieHitbox>(out CoopZombieHitbox hitbox) && hitbox.Agent != null)
            {
                if (hitbox.Agent.IsDead)
                    return true; // Dead collider: skip without counting as solid wall.

                int entityId = hitbox.Agent.EntityId != 0 ? hitbox.Agent.EntityId : RuntimeHelpers.GetHashCode(hitbox.Agent);
                if (ContainsEntityId(_hitEntityIds, recordedEntityCount, entityId))
                    return true; // Deduplicate multiple colliders on the same zombie.

                HitZoneKind zone = hitbox.Zone;
                bool isArmorDeflect = hitbox.Agent.IsArmoredTorsoHit(zone, ammoMod);
                int baseZoneDamage = zone == HitZoneKind.Head ? perPelletHeadDamage : perPelletBodyDamage;
                float zoneMultiplier = (hitbox.Agent.Archetype == ZombieArchetype.ArmoredRiot && (zone == HitZoneKind.ArmorVest || zone == HitZoneKind.Torso) && !isArmorDeflect)
                    ? 1.0f
                    : (zone == HitZoneKind.Head
                        ? 1.0f
                        : CoopDismembermentState.GetZoneDamageMultiplier(zone, isArmorDeflect));
                HitZoneKind feedbackZone = (hitbox.Agent.Archetype == ZombieArchetype.ArmoredRiot && zone == HitZoneKind.ArmorVest && !isArmorDeflect)
                    ? HitZoneKind.Torso
                    : zone;
                int zoneDamage = Mathf.Max(1, Mathf.RoundToInt(baseZoneDamage * zoneMultiplier));
                int appliedDamage = isPenetrated ? Mathf.Max(1, Mathf.RoundToInt(zoneDamage * 0.75f)) : zoneDamage;

                bool isHeadshot = feedbackZone == HitZoneKind.Head || feedbackZone == HitZoneKind.BossNodule;
                bool killed = hitbox.Agent.ApplyDamage(
                    appliedDamage,
                    feedbackZone,
                    isHeadshot,
                    ammoMod,
                    attacker,
                    hit.point,
                    pelletDir,
                    out DismemberHitOutcome outcome);

                if (recordedEntityCount < _hitEntityIds.Length)
                    _hitEntityIds[recordedEntityCount++] = entityId;

                result = new BallisticHitResult(
                    hit: true,
                    zombieEntityId: entityId,
                    isHeadshot: isHeadshot,
                    isArmorDeflect: isArmorDeflect,
                    killed: killed,
                    distanceMeters: hit.distance,
                    isPenetrated: isPenetrated,
                    point: hit.point,
                    normal: hit.normal,
                    hitZone: feedbackZone,
                    isEnvironmentHit: false,
                    dismembered: outcome.LimbSevered,
                    headPopped: outcome.HeadPopped);
                return true;
            }

            ZombieHitRegion hitRegion = null;
            IDamageable damageable = null;
            if (hit.collider.TryGetComponent<ZombieHitRegion>(out hitRegion))
            {
                damageable = hitRegion;
            }
            else
            {
                damageable = hit.collider.GetComponentInParent<IDamageable>();
                if (damageable is ZombieHitRegion parentRegion)
                    hitRegion = parentRegion;
                else if (damageable != null)
                    hitRegion = hit.collider.GetComponentInParent<ZombieHitRegion>();
            }

            if (damageable != null)
            {
                if (!damageable.IsAlive)
                    return true;

                int entityId;
                if (hitRegion != null && hitRegion.Owner != null)
                {
                    entityId = RuntimeHelpers.GetHashCode(hitRegion.Owner.gameObject);
                }
                else
                {
                    Component comp = damageable as Component;
                    entityId = comp != null ? RuntimeHelpers.GetHashCode(comp.gameObject) : RuntimeHelpers.GetHashCode(hit.collider);
                }

                if (ContainsEntityId(_hitEntityIds, recordedEntityCount, entityId))
                    return true;

                HitZoneKind zone = ResolveHitZone(hitRegion);
                bool isHeadshot = zone == HitZoneKind.Head || zone == HitZoneKind.BossNodule;
                int appliedDamage = isPenetrated ? Mathf.Max(1, Mathf.RoundToInt(perPelletBodyDamage * 0.75f)) : perPelletBodyDamage;
                var info = new DamageInfo
                {
                    Amount = appliedDamage,
                    BaseAmount = appliedDamage,
                    Multiplier = 1f,
                    ShotId = shotId,
                    HitCollider = hit.collider,
                    Direction = pelletDir,
                    Region = isHeadshot ? DamageRegion.Head : DamageRegion.Body,
                    BodyPart = hitRegion != null ? hitRegion.BodyPart : ZombieBodyPart.Torso,
                    Category = DamageCategory.Bullet,
                    SourcePosition = eyeOrigin,
                    HitPoint = hit.point,
                    HitNormal = hit.normal,
                    Instigator = instigator
                };

                bool killed;
                if (damageable is IDamageReceiptReceiver receiver)
                {
                    DamageReceipt receipt = receiver.ReceiveDamage(info);
                    killed = receipt.Terminal;
                }
                else
                {
                    damageable.TakeDamage(info);
                    killed = !damageable.IsAlive;
                }

                if (recordedEntityCount < _hitEntityIds.Length)
                    _hitEntityIds[recordedEntityCount++] = entityId;

                result = new BallisticHitResult(
                    hit: true,
                    zombieEntityId: entityId,
                    isHeadshot: isHeadshot,
                    isArmorDeflect: false,
                    killed: killed,
                    distanceMeters: hit.distance,
                    isPenetrated: isPenetrated,
                    point: hit.point,
                    normal: hit.normal,
                    hitZone: zone,
                    isEnvironmentHit: false);
                return true;
            }

            return false;
        }

        private static HitZoneKind ResolveHitZone(ZombieHitRegion hitRegion)
        {
            if (hitRegion == null)
                return HitZoneKind.Torso;

            switch (hitRegion.BodyPart)
            {
                case ZombieBodyPart.Head:
                    return HitZoneKind.Head;
                case ZombieBodyPart.Torso:
                    return HitZoneKind.Torso;
                case ZombieBodyPart.LeftArm:
                case ZombieBodyPart.LeftHand:
                    return HitZoneKind.LeftArm;
                case ZombieBodyPart.RightArm:
                case ZombieBodyPart.RightHand:
                    return HitZoneKind.RightArm;
                case ZombieBodyPart.LeftLeg:
                    return HitZoneKind.LeftLeg;
                case ZombieBodyPart.RightLeg:
                    return HitZoneKind.RightLeg;
                default:
                    return hitRegion.Region == DamageRegion.Head ? HitZoneKind.Head : HitZoneKind.Torso;
            }
        }

        private void RecordPelletResult(BallisticHitResult result, ref int totalHitCount)
        {
            if (totalHitCount < _pelletResults.Length)
            {
                _pelletResults[totalHitCount] = result;
            }
            totalHitCount++;
        }

        private static bool ContainsEntityId(int[] buffer, int count, int entityId)
        {
            for (int i = 0; i < count; i++)
            {
                if (buffer[i] == entityId)
                    return true;
            }
            return false;
        }

        private static bool IsSelfCollider(Collider col, GameObject instigator)
        {
            if (col == null || instigator == null)
                return false;
            Transform t = col.transform;
            Transform root = instigator.transform;
            return t == root || t.IsChildOf(root);
        }

        private static void SortHitsByDistance(RaycastHit[] buffer, int count)
        {
            for (int i = 1; i < count; i++)
            {
                RaycastHit key = buffer[i];
                int j = i - 1;
                while (j >= 0 && buffer[j].distance > key.distance)
                {
                    buffer[j + 1] = buffer[j];
                    j--;
                }
                buffer[j + 1] = key;
            }
        }

        private static void BuildBasis(Vector3 forward, out Vector3 right, out Vector3 up)
        {
            Vector3 refUp = Mathf.Abs(forward.y) > 0.99f ? Vector3.forward : Vector3.up;
            right = Vector3.Cross(refUp, forward).normalized;
            up = Vector3.Cross(forward, right).normalized;
        }
    }
}
