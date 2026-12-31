using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Attaches to blood ParticleSystems (arterial fountains, bullet hit bursts, severed stump spurts)
    /// so every blood droplet colliding with floors, walls, crates, or ceilings physically paints wet
    /// crimson blood decals / gravity wall drips at the exact collision point with 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopPhysicsBloodCollisionRelay : MonoBehaviour
    {
        private const int MaxEventsPerCallback = 16;
        private const float MinSpatialSpacingSqM = 0.0064f; // 0.08m

        public static int GlobalTotalParticleCollisionImpacts { get; private set; }

        private readonly List<ParticleCollisionEvent> _events = new List<ParticleCollisionEvent>(32);

        private ParticleSystem _ps;
        private float _volumeAreaPerHitM2 = 0.042f;
        private float _dropletSizeScale = 0.78f;
        private float _minImpactIntervalSec = 0.008f;
        private bool _preferAnimatedWallDrip = true;
        private float _lastImpactTime = -10f;
        private Vector3 _lastImpactPos;
        private bool _hasLastImpact;

        public int TotalCollisionImpactsProcessed { get; private set; }
        public int TotalDecalsPaintedFromCollisions { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            GlobalTotalParticleCollisionImpacts = 0;
        }

        public void Configure(
            ParticleSystem ps,
            int worldCollisionMask,
            float volumeAreaPerHitM2 = 0.042f,
            float dropletSizeScale = 0.78f,
            float minImpactIntervalSec = 0.008f,
            bool preferAnimatedWallDrip = true,
            float bounce = 0.015f,
            float dampen = 0.94f,
            float lifetimeLoss = 0.84f)
        {
            _ps = ps != null ? ps : GetComponent<ParticleSystem>();
            _volumeAreaPerHitM2 = (!float.IsNaN(volumeAreaPerHitM2) && volumeAreaPerHitM2 > 0.005f) ? volumeAreaPerHitM2 : 0.042f;
            _dropletSizeScale = (!float.IsNaN(dropletSizeScale) && dropletSizeScale > 0.1f) ? dropletSizeScale : 0.78f;
            _minImpactIntervalSec = (!float.IsNaN(minImpactIntervalSec) && minImpactIntervalSec >= 0f) ? minImpactIntervalSec : 0.008f;
            _preferAnimatedWallDrip = preferAnimatedWallDrip;

            if (_ps == null)
                return;

            ParticleSystem.CollisionModule col = _ps.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.collidesWith = worldCollisionMask;
            col.sendCollisionMessages = true;
            col.bounce = bounce;
            col.dampen = dampen;
            col.lifetimeLoss = lifetimeLoss;
            col.radiusScale = 0.10f;
            col.quality = ParticleSystemCollisionQuality.High;
        }

        private void Awake()
        {
            if (_ps == null)
                _ps = GetComponent<ParticleSystem>();
        }

        private void OnParticleCollision(GameObject other)
        {
            if (other == null || _ps == null || CoopGoreSettings.ReducedGoreEnabled)
                return;

            if (other.TryGetComponent<CoopZombieHitbox>(out _)
                || other.GetComponentInParent<CoopZombieAgent>() != null
                || other.GetComponentInParent<CoopPlayerController>() != null)
            {
                return;
            }

            if (other.TryGetComponent<Collider>(out Collider directCol)
                && (directCol.isTrigger || directCol is CharacterController))
            {
                return;
            }

            int count = _ps.GetCollisionEvents(other, _events);
            if (count <= 0)
                return;

            CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.EnsureInstance();
            if (decalPool == null)
                return;

            float now = Time.unscaledTime;
            int step = count > MaxEventsPerCallback ? Mathf.Max(1, count / MaxEventsPerCallback) : 1;
            int processed = 0;

            for (int i = 0; i < count && processed < MaxEventsPerCallback; i += step)
            {
                ParticleCollisionEvent ev = _events[i];
                Vector3 hitPos = ev.intersection;
                Vector3 hitNormal = ev.normal;
                if (hitNormal.sqrMagnitude < 0.0001f)
                    hitNormal = Vector3.up;
                else
                    hitNormal.Normalize();

                if (_hasLastImpact)
                {
                    if ((now - _lastImpactTime) < _minImpactIntervalSec
                        && (hitPos - _lastImpactPos).sqrMagnitude < MinSpatialSpacingSqM)
                    {
                        continue;
                    }
                }

                _hasLastImpact = true;
                _lastImpactPos = hitPos;
                _lastImpactTime = now;

                TotalCollisionImpactsProcessed++;
                GlobalTotalParticleCollisionImpacts++;

                int paintedSlot = decalPool.HandlePhysicalBloodParticleImpact(
                    hitPos,
                    hitNormal,
                    ev.velocity,
                    _volumeAreaPerHitM2,
                    _dropletSizeScale,
                    _preferAnimatedWallDrip);

                if (paintedSlot >= 0)
                    TotalDecalsPaintedFromCollisions++;

                processed++;
            }
        }
    }
}
