using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopZombieLocomotionPhase : byte
    {
        Idle = 0,
        ApproachWindow = 1,
        TearBarricade = 2,
        VaultWindow = 3,
        ChaseTarget = 4,
        AttackSwing = 5,
        Staggered = 6,
        Dead = 7,
        SpecialTelegraph = 8,
        VaultCover = 9,
        InvestigateDecoy = 10,
        KickAttack = 11,
        Turn = 12
    }

    public interface ICoopZombieDriver
    {
        int EntityId { get; }
        ZombieArchetype Archetype { get; }
        float CurrentHp { get; }
        bool IsAlive { get; }
        bool IsCrawler { get; }
        byte DismemberMask { get; }
        void InitializeSpawn(int entityId, ZombieArchetype archetype, float maxHp, float moveSpeed, Vector3 spawnPosition);
        void TickHostSimulation(float deltaTime, Vector3 targetPosition, bool hasValidTarget);
        void ApplyAuthoritativeDamage(float damage, byte hitZone, out bool severedToCrawler, out bool killed);
        void ApplyRemoteSnapshot(Vector3 position, float yawDegrees, byte animState, byte dismemberMask, float healthRatio, bool reducedGore);
    }

    public interface ICoopZombieDriverBinder
    {
        bool IsHostAuthority { get; }
        bool NavMeshAgentEnabled { get; }
        ZombieAnimState CurrentAnimState { get; }
        void ConfigureAuthority(bool isHostAuthority);
        void BindAgentContext(
            CoopZombieAgent agent,
            CoopZombieMatchController match,
            CoopBarricadeWindow barricade,
            Transform targetPlayer,
            CoopPolygonThemeCatalog catalog);
        void OnTimeSlicedHostTick(float sliceDt, Vector3 targetPosition, bool hasValidTarget);
        void NotifyDamageCommitted(
            float appliedDamage,
            HitZoneKind hitZone,
            bool isHeadshot,
            bool isMelee,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            out bool killed);
        void ApplyShoveStagger(float durationSeconds, Vector3 shoveDirection, float pushDistanceMeters);
        void SetLocomotionState(CoopZombieLocomotionPhase phase, float moveSpeed, bool isCrawler);
        void ResetForDespawn();
    }
}
