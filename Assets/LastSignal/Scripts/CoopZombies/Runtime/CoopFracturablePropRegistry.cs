using System;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC registry routing BallisticSurfaceImpactEvents to CoopFracturableProp assemblies.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopFracturablePropRegistry : MonoBehaviour, IBallisticSurfaceImpactListener
    {
        public const int MaxFracturableProps = 64;

        private readonly CoopFracturableProp[] _props = new CoopFracturableProp[MaxFracturableProps];
        private CoopBallisticProjectilePool _boundPool;

        public static CoopFracturablePropRegistry Instance { get; private set; }

        public int RegisteredPropCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
        }

        private void OnEnable()
        {
            if (Instance == null)
                Instance = this;
            EnsurePoolRegistered();
            ScanAndRegisterSceneProps();
        }

        private void OnDisable()
        {
            if (_boundPool != null)
            {
                _boundPool.UnregisterImpactListener(this);
                _boundPool = null;
            }
            CoopBallisticProjectilePool.Instance?.UnregisterImpactListener(this);
        }

        private void OnDestroy()
        {
            Array.Clear(_props, 0, _props.Length);
            RegisteredPropCount = 0;
            if (Instance == this)
                Instance = null;
        }

        public void EnsurePoolRegistered()
        {
            CoopBallisticProjectilePool pool = CoopBallisticProjectilePool.Instance;
            if (pool != null && !ReferenceEquals(_boundPool, pool))
            {
                pool.RegisterImpactListener(this);
                _boundPool = pool;
            }
        }

        public void ScanAndRegisterSceneProps()
        {
            CoopFracturableProp[] found = FindObjectsByType<CoopFracturableProp>();
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null)
                {
                    found[i].EnsureBuilt();
                    RegisterProp(found[i]);
                }
            }
        }

        public void RegisterProp(CoopFracturableProp prop)
        {
            if (prop == null)
                return;

            for (int i = 0; i < _props.Length; i++)
            {
                if (ReferenceEquals(_props[i], prop))
                    return;
            }

            for (int i = 0; i < _props.Length; i++)
            {
                if (_props[i] == null)
                {
                    _props[i] = prop;
                    RegisteredPropCount++;
                    return;
                }
            }
        }

        public void UnregisterProp(CoopFracturableProp prop)
        {
            if (prop == null)
                return;

            for (int i = 0; i < _props.Length; i++)
            {
                if (ReferenceEquals(_props[i], prop))
                {
                    _props[i] = null;
                    if (RegisteredPropCount > 0)
                        RegisteredPropCount--;
                    return;
                }
            }
        }

        public void IgnoreActorCollider(Collider col)
        {
            if (col == null)
                return;

            for (int i = 0; i < _props.Length; i++)
            {
                if (_props[i] != null)
                    _props[i].IgnoreActorCollider(col);
            }
        }

        public void ResetAllForNewMatch()
        {
            for (int i = 0; i < _props.Length; i++)
            {
                if (_props[i] != null)
                    _props[i].ResetForNewMatch();
            }
        }

        public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            if (impact.IsRemoteCosmeticOnly)
                return;

            Collider hitCol = impact.HitCollider;
            for (int i = 0; i < _props.Length; i++)
            {
                CoopFracturableProp prop = _props[i];
                if (prop == null || !prop.gameObject.activeInHierarchy)
                    continue;

                if (hitCol != null && prop.OwnsCollider(hitCol))
                {
                    prop.ApplyBallisticImpact(in impact);
                    return;
                }

                if (impact.Role == BallisticImpactRole.ShotgunClusterCenter &&
                    prop.IsWorldPointNearProp(impact.Point, 0.15f))
                {
                    prop.ApplyBallisticImpact(in impact);
                    return;
                }
            }
        }
    }
}
