using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using LastSignal.Noise;
using UnityEngine;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// Bridges S016 Co-op Zombies Noise Decoy emissions and zombie listeners in
    /// LastSignal.CoopZombies.Runtime to the real LastSignal.Noise.GameplayNoiseSystem
    /// inside LastSignal.Runtime without violating assembly isolation (ADR-008 / cz-s002).
    /// Zero steady-state heap allocations across listener registration, position sync, and emission.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopGameplayNoiseBridge : MonoBehaviour, ICoopGameplayNoiseBridge
    {
        private const int InitialListenerPoolCapacity = 64;

        private sealed class AgentNoiseListener : IGameplayNoiseListener
        {
            public ulong ListenerId { get; }
            public int AgentKey { get; private set; }
            public CoopZombieAgent Agent { get; private set; }
            public CoopAuditoryMemoryBridge AuditoryBridge { get; private set; }
            public GameplayNoiseEvent LastNoiseEvent { get; private set; }
            public bool HasReceivedNoise { get; private set; }
            public int ReceivedCount { get; private set; }

            public AgentNoiseListener(ulong listenerId)
            {
                ListenerId = listenerId == 0UL ? 1UL : listenerId;
            }

            public void Bind(int agentKey, CoopZombieAgent agent, CoopAuditoryMemoryBridge auditoryBridge)
            {
                AgentKey = agentKey;
                Agent = agent;
                AuditoryBridge = auditoryBridge;
                LastNoiseEvent = default;
                HasReceivedNoise = false;
                ReceivedCount = 0;
            }

            public void Reset()
            {
                AgentKey = 0;
                Agent = null;
                AuditoryBridge = null;
                LastNoiseEvent = default;
                HasReceivedNoise = false;
                ReceivedCount = 0;
            }

            public void ReceiveNoise(in GameplayNoiseEvent noise)
            {
                LastNoiseEvent = noise;
                HasReceivedNoise = true;
                ReceivedCount++;

                if (Agent != null && !Agent.IsDead && Agent.Archetype != ZombieArchetype.SignalHusk)
                {
                    if (AuditoryBridge != null)
                    {
                        bool isReload = noise.Category == GameplayNoiseCategory.Footstep;
                        AuditoryBridge.RecordNoiseEvent(noise.Position, noise.BaseRadiusMeters, noise.Intensity, isReload);
                    }

                    if (noise.Category == GameplayNoiseCategory.Generator)
                        Agent.NotifyHeardDecoyNoise(noise.Position, noise.BaseRadiusMeters);
                }
            }
        }

        private readonly Dictionary<int, AgentNoiseListener> _listenersByKey =
            new Dictionary<int, AgentNoiseListener>(InitialListenerPoolCapacity);
        private readonly List<AgentNoiseListener> _activeListeners =
            new List<AgentNoiseListener>(InitialListenerPoolCapacity);
        private readonly List<AgentNoiseListener> _listenerPool =
            new List<AgentNoiseListener>(InitialListenerPoolCapacity);

        private Func<double> _simulationTimeProvider;
        private Func<double> _defaultUnityTimeProvider;
        private Func<double> _cachedTimeProvider;
        private Func<bool> _cachedCanEmitProvider;
        private GameplayNoiseSystem _noiseSystem;
        private ulong _actionSequence;
        private ulong _nextListenerId;
        private bool _poolInitialized;
        private bool _canEmit = true;

        public ulong AcceptedEventCount => _noiseSystem != null ? _noiseSystem.AcceptedCount : 0UL;
        public int RegisteredListenerCount => _noiseSystem != null ? _noiseSystem.ListenerCount : 0;
        public GameplayNoiseSystem NativeNoiseSystem => _noiseSystem;

        private void Awake()
        {
            EnsureDelegatesAndPool();
            EnsureNoiseSystem();
        }

        private void OnDestroy()
        {
            _canEmit = false;
            ClearAllListenersToPool();
            _noiseSystem?.End();
            _noiseSystem = null;
        }

        public void InitializeSession(Func<double> simulationTimeProvider)
        {
            EnsureDelegatesAndPool();
            _canEmit = true;
            _simulationTimeProvider = simulationTimeProvider ?? _defaultUnityTimeProvider;
            RecreateNoiseSystem(reRegisterExisting: true);
        }

        public bool EmitDecoyNoise(ulong sourceId, Vector3 position, float radiusMeters, float intensity, float ttlSeconds)
        {
            EnsureNoiseSystem();
            if (_noiseSystem == null || !_noiseSystem.Active)
                return false;

            if (!GameplayNoiseSystem.ValidPosition(position))
                return false;

            ulong safeSourceId = sourceId == 0UL ? 1UL : sourceId;
            float safeRadius = float.IsNaN(radiusMeters) || float.IsInfinity(radiusMeters)
                ? BalanceCatalog.NoiseDecoyRadiusMeters
                : Mathf.Clamp(radiusMeters, 1f, 128f);
            float safeIntensity = float.IsNaN(intensity) || float.IsInfinity(intensity)
                ? 1.0f
                : Mathf.Clamp01(intensity);
            float safeTtl = float.IsNaN(ttlSeconds) || float.IsInfinity(ttlSeconds)
                ? BalanceCatalog.NoiseDecoyDurationSeconds
                : Mathf.Clamp(ttlSeconds, 0.1f, 30f);

            var profile = new GameplayNoiseProfile(safeRadius, safeIntensity, safeTtl);
            if (!profile.Valid)
                return false;

            var request = new GameplayNoiseRequest(
                safeSourceId,
                position,
                GameplayNoiseCategory.Generator,
                profile,
                ++_actionSequence);

            return _noiseSystem.TryEmit(in request, out _);
        }

        public void RegisterZombieAgent(CoopZombieAgent agent)
        {
            if (agent == null || agent.IsDead)
                return;

            EnsureNoiseSystem();
            if (_noiseSystem == null || !_noiseSystem.Active)
                return;

            int key = ResolveAgentKey(agent);
            Vector3 position = agent.transform.position;
            if (!GameplayNoiseSystem.ValidPosition(position))
                return;

            if (_listenersByKey.TryGetValue(key, out AgentNoiseListener existing))
            {
                _noiseSystem.UpdatePosition(existing, position);
                return;
            }

            AgentNoiseListener listener = RentListener();
            agent.TryGetComponent(out CoopAuditoryMemoryBridge auditoryBridge);
            listener.Bind(key, agent, auditoryBridge);

            if (_noiseSystem.Register(listener, position))
            {
                _listenersByKey.Add(key, listener);
                _activeListeners.Add(listener);
            }
            else
            {
                ReturnListener(listener);
            }
        }

        public void UnregisterZombieAgent(CoopZombieAgent agent)
        {
            if (agent == null)
                return;

            int key = ResolveAgentKey(agent);
            if (!_listenersByKey.TryGetValue(key, out AgentNoiseListener listener))
                return;

            _listenersByKey.Remove(key);
            RemoveActiveListenerSwapBack(listener);
            _noiseSystem?.Unregister(listener);
            ReturnListener(listener);
        }

        public void SyncZombiePosition(CoopZombieAgent agent)
        {
            if (agent == null || agent.IsDead || _noiseSystem == null || !_noiseSystem.Active)
                return;

            int key = ResolveAgentKey(agent);
            if (!_listenersByKey.TryGetValue(key, out AgentNoiseListener listener))
                return;

            Vector3 position = agent.transform.position;
            if (!GameplayNoiseSystem.ValidPosition(position))
                return;

            _noiseSystem.UpdatePosition(listener, position);
        }

        public bool TryGetLastNoiseEvent(CoopZombieAgent agent, out GameplayNoiseEvent noiseEvent)
        {
            if (agent != null &&
                _listenersByKey.TryGetValue(ResolveAgentKey(agent), out AgentNoiseListener listener) &&
                listener.HasReceivedNoise)
            {
                noiseEvent = listener.LastNoiseEvent;
                return true;
            }

            noiseEvent = default;
            return false;
        }

        public void ResetSession()
        {
            EnsureDelegatesAndPool();
            _canEmit = true;
            ClearAllListenersToPool();
            _noiseSystem?.End();
            _actionSequence = 0UL;
            _noiseSystem = new GameplayNoiseSystem(_cachedTimeProvider, _cachedCanEmitProvider);
        }

        private void EnsureDelegatesAndPool()
        {
            if (_defaultUnityTimeProvider == null)
                _defaultUnityTimeProvider = () => Time.timeAsDouble;

            if (_cachedTimeProvider == null)
                _cachedTimeProvider = GetSafeSimulationTime;

            if (_cachedCanEmitProvider == null)
                _cachedCanEmitProvider = CanEmitNoise;

            if (_simulationTimeProvider == null)
                _simulationTimeProvider = _defaultUnityTimeProvider;

            if (!_poolInitialized)
            {
                _poolInitialized = true;
                for (int i = 0; i < InitialListenerPoolCapacity; i++)
                    _listenerPool.Add(new AgentNoiseListener(++_nextListenerId));
            }
        }

        private void EnsureNoiseSystem()
        {
            EnsureDelegatesAndPool();
            if (_noiseSystem == null || !_noiseSystem.Active)
                _noiseSystem = new GameplayNoiseSystem(_cachedTimeProvider, _cachedCanEmitProvider);
        }

        private void RecreateNoiseSystem(bool reRegisterExisting)
        {
            if (_noiseSystem != null)
            {
                for (int i = 0; i < _activeListeners.Count; i++)
                    _noiseSystem.Unregister(_activeListeners[i]);
                _noiseSystem.End();
            }

            _actionSequence = 0UL;
            _noiseSystem = new GameplayNoiseSystem(_cachedTimeProvider, _cachedCanEmitProvider);

            if (!reRegisterExisting)
            {
                ClearAllListenersToPool();
                return;
            }

            for (int i = _activeListeners.Count - 1; i >= 0; i--)
            {
                AgentNoiseListener listener = _activeListeners[i];
                CoopZombieAgent agent = listener.Agent;
                if (agent == null || agent.IsDead || !GameplayNoiseSystem.ValidPosition(agent.transform.position) ||
                    !_noiseSystem.Register(listener, agent.transform.position))
                {
                    _listenersByKey.Remove(listener.AgentKey);
                    RemoveActiveListenerAtSwapBack(i);
                    ReturnListener(listener);
                }
            }
        }

        private void ClearAllListenersToPool()
        {
            for (int i = _activeListeners.Count - 1; i >= 0; i--)
            {
                AgentNoiseListener listener = _activeListeners[i];
                _noiseSystem?.Unregister(listener);
                ReturnListener(listener);
            }

            _activeListeners.Clear();
            _listenersByKey.Clear();
        }

        private AgentNoiseListener RentListener()
        {
            int count = _listenerPool.Count;
            if (count > 0)
            {
                int lastIndex = count - 1;
                AgentNoiseListener pooled = _listenerPool[lastIndex];
                _listenerPool.RemoveAt(lastIndex);
                return pooled;
            }

            return new AgentNoiseListener(++_nextListenerId);
        }

        private void ReturnListener(AgentNoiseListener listener)
        {
            if (listener == null)
                return;

            listener.Reset();
            _listenerPool.Add(listener);
        }

        private void RemoveActiveListenerSwapBack(AgentNoiseListener listener)
        {
            for (int i = _activeListeners.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_activeListeners[i], listener))
                {
                    RemoveActiveListenerAtSwapBack(i);
                    return;
                }
            }
        }

        private void RemoveActiveListenerAtSwapBack(int index)
        {
            int last = _activeListeners.Count - 1;
            if (index != last)
                _activeListeners[index] = _activeListeners[last];
            _activeListeners.RemoveAt(last);
        }

        private static int ResolveAgentKey(CoopZombieAgent agent)
        {
            return agent.GetEntityId().GetHashCode();
        }

        private double GetSafeSimulationTime()
        {
            double raw = _simulationTimeProvider != null ? _simulationTimeProvider() : Time.timeAsDouble;
            if (!double.IsFinite(raw) || raw < 0.0)
                return 1.0;

            return raw < 1.0 ? 1.0 : raw;
        }

        private bool CanEmitNoise()
        {
            return _canEmit && enabled;
        }
    }
}
