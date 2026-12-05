using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using LastSignal.Noise;
using UnityEngine;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// Bridges S015 Stalker auditory tracking in LastSignal.CoopZombies.Runtime to the real
    /// LastSignal.ZombieAuditoryMemory &amp; GameplayNoiseEvent pipeline inside LastSignal.Runtime
    /// without violating assembly isolation (ADR-008 / cz-s002).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopAuditoryMemoryBridge : MonoBehaviour, ICoopAuditoryMemoryBridge
    {
        private readonly ZombieAuditoryMemory _memory = new ZombieAuditoryMemory();

        private CoopZombieAgent _agent;
        private ZombieArchetype _archetype;
        private ulong _epoch = 1UL;
        private ulong _sequence;
        private double _simTime = 1.0;

        public bool HasActiveStimulus => _memory.HasStimulus;
        public Vector3 StimulusPosition => _memory.HasStimulus ? _memory.Stimulus.Event.Position : Vector3.zero;
        public float StimulusConfidence => _memory.Confidence(BalanceCatalog.StalkerAuditoryMemorySeconds);
        public bool WasReloadStimulus { get; private set; }
        public ZombieAuditoryMemory NativeMemory => _memory;

        public void BindAgent(CoopZombieAgent agent, ZombieArchetype archetype)
        {
            _agent = agent;
            _archetype = archetype;
        }

        public void RecordNoiseEvent(Vector3 position, float radiusMeters, float intensity, bool isReload)
        {
            if (_agent != null && _agent.IsDead)
                return;

            float safeRadius = Mathf.Clamp(radiusMeters, 1f, 128f);
            float safeIntensity = Mathf.Clamp01(intensity);
            float ttl = BalanceCatalog.StalkerAuditoryMemorySeconds;

            Vector3 origin = _agent != null ? _agent.transform.position : transform.position;
            float dist = Vector3.Distance(origin, position);
            if (dist > safeRadius)
                return;

            float attenuation = Mathf.Clamp01(1f - (dist / safeRadius));
            float strength = Mathf.Max(0.05f, safeIntensity * attenuation);

            GameplayNoiseCategory category = isReload ? GameplayNoiseCategory.Footstep : GameplayNoiseCategory.Gunshot;
            var profile = new GameplayNoiseProfile(safeRadius, safeIntensity, ttl);
            if (!profile.Valid)
                return;

            _sequence++;
            var request = new GameplayNoiseRequest(
                source: 1UL,
                position: position,
                category: category,
                profile: profile,
                actionId: isReload ? 2UL : 1UL);

            var noiseEvent = new GameplayNoiseEvent(new GameplayNoiseId(_epoch, _sequence), request, _simTime);
            var stimulus = new ZombieAuditoryStimulus(noiseEvent, origin, strength, occluded: false);
            if (_memory.Receive(in stimulus, ttl))
            {
                WasReloadStimulus = isReload;
            }
        }

        public void TickMemory(float dt)
        {
            if (dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt))
                return;

            _simTime += dt;
            _memory.Advance(dt, BalanceCatalog.StalkerAuditoryMemorySeconds);
            if (!_memory.HasStimulus)
                WasReloadStimulus = false;
        }

        public void ConsumeStimulus()
        {
            _memory.Consume();
            WasReloadStimulus = false;
        }

        public void ResetMemory()
        {
            _memory.Clear();
            WasReloadStimulus = false;
            _sequence = 0UL;
            _simTime = 1.0;
        }
    }
}
