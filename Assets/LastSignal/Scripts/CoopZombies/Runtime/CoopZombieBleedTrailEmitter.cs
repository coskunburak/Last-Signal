using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Lightweight zero-GC emitter attached to CoopZombieAgent that deposits distance-stepped
    /// wounded bleed droplets, movement-aligned crawler drag smears, and corpse collapse pools.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombieBleedTrailEmitter : MonoBehaviour
    {
        private ZombieBleedTrailState _state;
        private Vector3 _lastPosition;
        private bool _hasLastPosition;
        private bool _deathPoolSpawned;

        public void ResetTrail(Vector3 currentPosition)
        {
            _state.Reset();
            _lastPosition = currentPosition;
            _hasLastPosition = true;
            _deathPoolSpawned = false;
        }

        public bool StepTrail(
            Vector3 currentPosition,
            float dt,
            float healthRatio01,
            bool isDead,
            bool isCrawler,
            byte dismemberMask)
        {
            if (!_hasLastPosition)
            {
                _lastPosition = currentPosition;
                _hasLastPosition = true;
                return false;
            }

            Vector3 delta = currentPosition - _lastPosition;
            delta.y = 0f;
            float dist = delta.magnitude;
            _lastPosition = currentPosition;

            BleedTrailStepDecision decision = _state.Step(
                dist,
                dt,
                healthRatio01,
                isDead,
                isCrawler,
                dismemberMask,
                CoopGoreSettings.ReducedGoreEnabled);

            if (!decision.ShouldEmit)
                return false;

            CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.Instance;
            if (decalPool == null)
                return false;

            Vector3 moveDir = dist > 0.0001f ? (delta / dist) : transform.forward;
            int slot = decalPool.SpawnBleedTrailMark(
                currentPosition,
                moveDir,
                decision.IsCrawlerDrag,
                decision.Severity01,
                decision.LateralJitterSign);

            if (!decision.IsCrawlerDrag && CoopArterialSprayPool.Instance != null)
            {
                CoopArterialSprayPool.Instance.EmitVisualBloodStreamDroplet(
                    currentPosition + Vector3.up * 0.68f,
                    Vector3.down * 0.45f,
                    sizeScale: 0.55f);
            }

            return slot >= 0;
        }

        public void NotifyCorpseCollapsed(Vector3 corpseWorldPos)
        {
            if (_deathPoolSpawned || CoopGoreSettings.ReducedGoreEnabled)
                return;

            _deathPoolSpawned = true;
            CoopExpandingBloodDecalPool.Instance?.SpawnExpandingFloorPool(
                corpseWorldPos,
                minRadiusM: 0.22f,
                maxRadiusM: 0.85f,
                expandDurationSec: 3.2f);
        }
    }
}
