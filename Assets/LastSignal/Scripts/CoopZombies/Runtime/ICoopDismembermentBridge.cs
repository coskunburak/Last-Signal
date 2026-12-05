using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Runtime-to-Bridge contract for S014 zombie limb dismemberment, Head-Pop, and Crawler presentation.
    /// Keeps LastSignal.CoopZombies.Runtime decoupled from LastSignal.Runtime.
    /// </summary>
    public interface ICoopDismembermentBridge
    {
        byte DismemberMask { get; }
        bool IsCrawler { get; }
        bool IsHeadPopped { get; }

        void BindAgent(CoopZombieAgent agent, CoopZombieMatchController match, CoopPolygonThemeCatalog catalog);
        void ResetForSpawn(ZombieArchetype archetype, float maxHealth);
        void PresentSeverOutcome(in DismemberHitOutcome outcome, Vector3 hitPoint, Vector3 hitDirection);
        void ApplyRemoteDismemberMask(byte dismemberMask, bool isDead, bool reducedGore);
        void RestorePreservedDismemberMask(byte dismemberMask, bool isCrawler, bool isDead, bool reducedGore);
        void ResetForDespawn();
    }
}
