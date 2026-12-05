using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Hitbox collider binding component linking anatomical prefab child colliders back to a host CoopZombieAgent.
    /// </summary>
    public sealed class CoopZombieHitbox : MonoBehaviour
    {
        public CoopZombieAgent Agent { get; private set; }
        public bool IsHead { get; private set; }
        public HitZoneKind Zone { get; private set; }

        public void Bind(CoopZombieAgent agent, bool isHead)
        {
            Agent = agent;
            IsHead = isHead;
            Zone = isHead ? HitZoneKind.Head : HitZoneKind.Torso;
        }

        public void Bind(CoopZombieAgent agent, HitZoneKind zone)
        {
            Agent = agent;
            Zone = zone;
            IsHead = zone == HitZoneKind.Head;
        }
    }
}
