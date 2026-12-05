using System;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Narrow Runtime-to-Bridge contract for forwarding tactical Noise Decoy emissions
    /// and tracking zombie listeners without referencing LastSignal.Runtime (S016).
    /// </summary>
    public interface ICoopGameplayNoiseBridge
    {
        void InitializeSession(Func<double> simulationTimeProvider);
        bool EmitDecoyNoise(ulong sourceId, Vector3 position, float radiusMeters, float intensity, float ttlSeconds);
        void RegisterZombieAgent(CoopZombieAgent agent);
        void UnregisterZombieAgent(CoopZombieAgent agent);
        void SyncZombiePosition(CoopZombieAgent agent);
        void ResetSession();
        ulong AcceptedEventCount { get; }
        int RegisteredListenerCount { get; }
    }
}
