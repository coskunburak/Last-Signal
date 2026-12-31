using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum BallisticImpactRole : byte
    {
        StandardEmbed = 0,
        RicochetGouge = 1,
        PenetrationEntry = 2,
        PenetrationExit = 3,
        ShotgunClusterCenter = 4,
        ShotgunClusterSatellite = 5
    }

    /// <summary>
    /// Zero-GC surface impact payload emitted by CoopBallisticProjectilePool to Phases 2-4 listeners.
    /// </summary>
    public readonly struct BallisticSurfaceImpactEvent
    {
        public readonly uint ShotId;
        public readonly int PelletIndex;
        public readonly int TotalPelletsInShot;
        public readonly WeaponId WeaponId;
        public readonly OverclockTier OverclockTier;
        public readonly AmmoModType AmmoMod;
        public readonly Vector3 Point;
        public readonly Vector3 Normal;
        public readonly Vector3 IncomingDirection;
        public readonly Vector3 ReflectedDirection;
        public readonly float DistanceFromMuzzleMeters;
        public readonly float GrazingAngleDeg;
        public readonly float EnergyRatio01;
        public readonly float ImpulseNs;
        public readonly float StructuralDamage;
        public readonly BallisticSurfaceKind SurfaceKind;
        public readonly BallisticImpactRole Role;
        public readonly Collider HitCollider;
        public readonly Rigidbody AttachedRigidbody;
        public readonly bool IsRemoteCosmeticOnly;

        public BallisticSurfaceImpactEvent(
            uint shotId,
            int pelletIndex,
            int totalPelletsInShot,
            WeaponId weaponId,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            Vector3 point,
            Vector3 normal,
            Vector3 incomingDirection,
            Vector3 reflectedDirection,
            float distanceFromMuzzleMeters,
            float grazingAngleDeg,
            float energyRatio01,
            float impulseNs,
            float structuralDamage,
            BallisticSurfaceKind surfaceKind,
            BallisticImpactRole role,
            Collider hitCollider,
            Rigidbody attachedRigidbody,
            bool isRemoteCosmeticOnly)
        {
            ShotId = shotId;
            PelletIndex = pelletIndex;
            TotalPelletsInShot = totalPelletsInShot;
            WeaponId = weaponId;
            OverclockTier = overclockTier;
            AmmoMod = ammoMod;
            Point = point;
            Normal = normal;
            IncomingDirection = incomingDirection;
            ReflectedDirection = reflectedDirection;
            DistanceFromMuzzleMeters = distanceFromMuzzleMeters;
            GrazingAngleDeg = grazingAngleDeg;
            EnergyRatio01 = energyRatio01;
            ImpulseNs = impulseNs;
            StructuralDamage = structuralDamage;
            SurfaceKind = surfaceKind;
            Role = role;
            HitCollider = hitCollider;
            AttachedRigidbody = attachedRigidbody;
            IsRemoteCosmeticOnly = isRemoteCosmeticOnly;
        }
    }

    public interface IBallisticSurfaceImpactListener
    {
        void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact);
    }
}
