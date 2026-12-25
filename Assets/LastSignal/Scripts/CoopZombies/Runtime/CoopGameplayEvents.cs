using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public readonly struct ZombieKilledEvent
    {
        public readonly int ZombieId;
        public readonly int KillerPlayerId;
        public readonly ZombieArchetype Archetype;
        public readonly bool WasHeadshot;
        public readonly int PointsAwarded;
        public readonly Vector3 WorldPosition;

        public ZombieKilledEvent(
            int zombieId,
            int killerPlayerId,
            ZombieArchetype archetype,
            bool wasHeadshot,
            int pointsAwarded,
            Vector3 worldPosition)
        {
            ZombieId = zombieId;
            KillerPlayerId = killerPlayerId;
            Archetype = archetype;
            WasHeadshot = wasHeadshot;
            PointsAwarded = pointsAwarded;
            WorldPosition = worldPosition;
        }
    }

    public readonly struct WaveChangedEvent
    {
        public readonly int PreviousWave;
        public readonly int CurrentWave;
        public readonly bool IsBossWave;
        public readonly ArenaMapId MapId;

        public WaveChangedEvent(
            int previousWave,
            int currentWave,
            bool isBossWave,
            ArenaMapId mapId)
        {
            PreviousWave = previousWave;
            CurrentWave = currentWave;
            IsBossWave = isBossWave;
            MapId = mapId;
        }
    }

    public readonly struct PerkAcquiredEvent
    {
        public readonly int PlayerId;
        public readonly int PerkId;
        public readonly int TotalPerksOwned;

        public PerkAcquiredEvent(int playerId, int perkId, int totalPerksOwned)
        {
            PlayerId = playerId;
            PerkId = perkId;
            TotalPerksOwned = totalPerksOwned;
        }
    }

    public readonly struct FlashlightFaultEvent
    {
        public readonly int PlayerId;
        public readonly FlashlightFaultKind FaultKind;
        public readonly float DurationSeconds;

        public FlashlightFaultEvent(int playerId, FlashlightFaultKind faultKind, float durationSeconds)
        {
            PlayerId = playerId;
            FaultKind = faultKind;
            DurationSeconds = durationSeconds;
        }
    }
}
