using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC per-pellet solid environment strike telemetry captured by CoopBallisticsResolver.
    /// </summary>
    public readonly struct BallisticEnvironmentHit
    {
        public readonly int PelletIndex;
        public readonly uint ShotId;
        public readonly WeaponId WeaponId;
        public readonly OverclockTier OverclockTier;
        public readonly AmmoModType AmmoMod;
        public readonly Vector3 Point;
        public readonly Vector3 Normal;
        public readonly Vector3 IncomingDirection;
        public readonly float DistanceMeters;
        public readonly float GrazingAngleDeg;
        public readonly float IncidenceCosine;
        public readonly BallisticSurfaceKind SurfaceKind;
        public readonly bool WasPenetratedThroughZombie;
        public readonly Collider HitCollider;
        public readonly Rigidbody AttachedRigidbody;

        public BallisticEnvironmentHit(
            int pelletIndex,
            uint shotId,
            WeaponId weaponId,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            Vector3 point,
            Vector3 normal,
            Vector3 incomingDirection,
            float distanceMeters,
            float grazingAngleDeg,
            BallisticSurfaceKind surfaceKind,
            bool wasPenetratedThroughZombie,
            Collider hitCollider,
            Rigidbody attachedRigidbody)
        {
            PelletIndex = pelletIndex;
            ShotId = shotId;
            WeaponId = weaponId;
            OverclockTier = overclockTier;
            AmmoMod = ammoMod;
            Point = point;
            Normal = normal;
            IncomingDirection = incomingDirection;
            DistanceMeters = distanceMeters;
            GrazingAngleDeg = grazingAngleDeg;
            IncidenceCosine = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(incomingDirection, normal)));
            SurfaceKind = surfaceKind;
            WasPenetratedThroughZombie = wasPenetratedThroughZombie;
            HitCollider = hitCollider;
            AttachedRigidbody = attachedRigidbody;
        }
    }
}
