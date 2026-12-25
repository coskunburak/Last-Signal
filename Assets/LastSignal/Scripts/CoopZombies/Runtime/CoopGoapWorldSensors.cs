using CrashKonijn.Agent.Core;
using CrashKonijn.Goap.Core;
using CrashKonijn.Goap.Runtime;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Optional tactical AI brain contract delegated to by CoopZombieAgent for special infected and bosses.
    /// Regular horde zombies have a null reference and incur zero GOAP/BT overhead.
    /// </summary>
    public interface ITacticalAiBrain
    {
        bool TryTickTacticalBrain(
            CoopZombieAgent agent,
            in ZombieContext context,
            float sliceDt,
            Vector3 targetPosition,
            ref Vector3 steeringDestination,
            out bool shouldHoldPosition);
    }

    public sealed class PlayerLineOfSightKey : WorldKeyBase { }
    public sealed class WeakBarricadeKey : WorldKeyBase { }
    public sealed class FlankPositionKey : WorldKeyBase { }
    public sealed class BarricadeBreachedKey : WorldKeyBase { }
    public sealed class ScreamRangeKey : WorldKeyBase { }
    public sealed class PlayerEliminatedKey : WorldKeyBase { }

    public sealed class FlankTargetKey : TargetKeyBase { }
    public sealed class WeakBarricadeTargetKey : TargetKeyBase { }
    public sealed class ScreamPositionTargetKey : TargetKeyBase { }
    public sealed class PlayerTargetKey : TargetKeyBase { }

    /// <summary>
    /// Zero-GC world sensor detecting player line-of-sight / aiming pressure against the special infected.
    /// </summary>
    public sealed class PlayerLineOfSightSensor : LocalWorldSensorBase
    {
        private readonly RaycastHit[] _losHits = new RaycastHit[2];

        public override void Created() { }
        public override void Update() { }

        public override SenseValue Sense(IActionReceiver agent, IComponentReference references)
        {
            CoopSpecialInfectedGoapBrain brain = references.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            if (brain == null)
                return new SenseValue(false);

            if (brain.PlayerAimingAtSelf)
                return new SenseValue(true);

            if (!brain.UsePhysicsLineOfSightProbe)
                return new SenseValue(false);

            Vector3 origin = brain.transform.position + Vector3.up * 1.4f;
            Vector3 target = brain.PlayerWorldPosition + Vector3.up * 1.4f;
            Vector3 delta = target - origin;
            float distSq = delta.sqrMagnitude;
            if (distSq < 0.01f)
                return new SenseValue(true);

            float dist = Mathf.Sqrt(distSq);
            int hits = Physics.RaycastNonAlloc(origin, delta / dist, _losHits, dist, ~0, QueryTriggerInteraction.Ignore);
            return new SenseValue(hits == 0);
        }
    }

    /// <summary>
    /// Zero-GC world sensor exposing whether a weak barricade is nearby to breach.
    /// </summary>
    public sealed class WeakBarricadeSensor : LocalWorldSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override SenseValue Sense(IActionReceiver agent, IComponentReference references)
        {
            CoopSpecialInfectedGoapBrain brain = references.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            return new SenseValue(brain != null && brain.HasWeakBarricadeNearby);
        }
    }

    public sealed class FlankPositionSensor : LocalWorldSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override SenseValue Sense(IActionReceiver agent, IComponentReference references)
        {
            return new SenseValue(0);
        }
    }

    public sealed class BarricadeBreachedSensor : LocalWorldSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override SenseValue Sense(IActionReceiver agent, IComponentReference references)
        {
            CoopSpecialInfectedGoapBrain brain = references.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            bool breached = brain != null && !brain.HasWeakBarricadeNearby;
            return new SenseValue(breached ? 1 : 0);
        }
    }

    public sealed class ScreamRangeSensor : LocalWorldSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override SenseValue Sense(IActionReceiver agent, IComponentReference references)
        {
            return new SenseValue(0);
        }
    }

    public sealed class PlayerEliminatedSensor : LocalWorldSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override SenseValue Sense(IActionReceiver agent, IComponentReference references)
        {
            return new SenseValue(0);
        }
    }

    /// <summary>
    /// Zero-GC target sensor computing deterministic +/-65 degree flank or cover-reposition coordinates.
    /// Reuses the existing PositionTarget instance in-place to preserve 0 B/frame steady-state GC.
    /// </summary>
    public sealed class FlankTargetSensor : LocalTargetSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override ITarget Sense(IActionReceiver agent, IComponentReference references, ITarget existingTarget)
        {
            CoopSpecialInfectedGoapBrain brain = references.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            Vector3 selfPos = brain != null ? brain.transform.position : Vector3.zero;
            Vector3 playerPos = brain != null ? brain.PlayerWorldPosition : selfPos;
            int entityId = brain != null ? brain.EntityId : 0;

            float angle = SpecialInfectedTacticsDomain.ComputeFlankAngleDegrees(entityId);
            float dx = selfPos.x - playerPos.x;
            float dz = selfPos.z - playerPos.z;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            float standOff = brain != null && brain.ActiveGoalKind == TacticalGoalKind.RepositionCover
                ? Mathf.Max(8f, dist)
                : Mathf.Max(2.5f, Mathf.Min(dist * 0.75f, 6f));

            SpecialInfectedTacticsDomain.ComputeFlankOffsetXZ(
                selfPos.x,
                selfPos.z,
                playerPos.x,
                playerPos.z,
                angle,
                standOff,
                out float destX,
                out float destZ);

            Vector3 pos = new Vector3(destX, playerPos.y, destZ);
            if (existingTarget is PositionTarget reusable)
                return reusable.SetPosition(pos);

            return new PositionTarget(pos);
        }
    }

    public sealed class WeakBarricadeTargetSensor : LocalTargetSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override ITarget Sense(IActionReceiver agent, IComponentReference references, ITarget existingTarget)
        {
            CoopSpecialInfectedGoapBrain brain = references.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            Vector3 pos = brain != null ? brain.WeakBarricadeWorldPosition : Vector3.zero;

            if (existingTarget is PositionTarget reusable)
                return reusable.SetPosition(pos);

            return new PositionTarget(pos);
        }
    }

    public sealed class ScreamPositionTargetSensor : LocalTargetSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override ITarget Sense(IActionReceiver agent, IComponentReference references, ITarget existingTarget)
        {
            CoopSpecialInfectedGoapBrain brain = references.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            Vector3 selfPos = brain != null ? brain.transform.position : Vector3.zero;
            Vector3 playerPos = brain != null ? brain.PlayerWorldPosition : selfPos;

            SpecialInfectedTacticsDomain.ComputeScreamRangePointXZ(
                selfPos.x,
                selfPos.z,
                playerPos.x,
                playerPos.z,
                out float destX,
                out float destZ);

            Vector3 pos = new Vector3(destX, playerPos.y, destZ);
            if (existingTarget is PositionTarget reusable)
                return reusable.SetPosition(pos);

            return new PositionTarget(pos);
        }
    }

    public sealed class PlayerTargetSensor : LocalTargetSensorBase
    {
        public override void Created() { }
        public override void Update() { }

        public override ITarget Sense(IActionReceiver agent, IComponentReference references, ITarget existingTarget)
        {
            CoopSpecialInfectedGoapBrain brain = references.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            Vector3 pos = brain != null ? brain.PlayerWorldPosition : Vector3.zero;

            if (existingTarget is PositionTarget reusable)
                return reusable.SetPosition(pos);

            return new PositionTarget(pos);
        }
    }
}
