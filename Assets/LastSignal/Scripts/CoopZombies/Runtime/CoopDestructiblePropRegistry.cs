using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC registry routing BallisticSurfaceImpactEvents to CoopDestructibleProp instances
    /// and emitting 4-byte authoritative stage packets for 4-player Co-op sync.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDestructiblePropRegistry : MonoBehaviour, IBallisticSurfaceImpactListener
    {
        public const int MaxRegisteredProps = 128;

        private readonly CoopDestructibleProp[] _props = new CoopDestructibleProp[MaxRegisteredProps];
        private ushort _nextAutoNetId = 1;
        private CoopBallisticProjectilePool _boundPool;

        public static CoopDestructiblePropRegistry Instance { get; private set; }

        public int RegisteredPropCount { get; private set; }
        public int TotalAuthoritativeStageBroadcasts { get; private set; }
        public int TotalRemoteStagePacketsApplied { get; private set; }
        public DestructiblePropStatePacket LastBroadcastPacket { get; private set; }

        public event Action<DestructiblePropStatePacket> OnAuthoritativeStageChanged;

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
        }

        private void Update()
        {
            EnsurePoolRegistered();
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

        private void EnsurePoolRegistered()
        {
            CoopBallisticProjectilePool pool = CoopBallisticProjectilePool.Instance;
            if (pool != null && !ReferenceEquals(_boundPool, pool))
            {
                pool.RegisterImpactListener(this);
                _boundPool = pool;
            }
        }

        private void OnDestroy()
        {
            OnAuthoritativeStageChanged = null;
            Array.Clear(_props, 0, _props.Length);
            RegisteredPropCount = 0;
            if (Instance == this)
                Instance = null;
        }

        public void RegisterProp(CoopDestructibleProp prop)
        {
            if (prop == null)
                return;

            for (int i = 0; i < _props.Length; i++)
            {
                if (ReferenceEquals(_props[i], prop))
                    return;
            }

            if (prop.PropNetId == 0)
            {
                prop.AssignNetId(_nextAutoNetId++);
                if (_nextAutoNetId == 0)
                    _nextAutoNetId = 1;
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

        public void UnregisterProp(CoopDestructibleProp prop)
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

        public bool TryFindByNetId(ushort propNetId, out CoopDestructibleProp prop)
        {
            if (propNetId != 0)
            {
                for (int i = 0; i < _props.Length; i++)
                {
                    CoopDestructibleProp candidate = _props[i];
                    if (candidate != null && candidate.PropNetId == propNetId)
                    {
                        prop = candidate;
                        return true;
                    }
                }
            }

            prop = null;
            return false;
        }

        public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            if (impact.IsRemoteCosmeticOnly || impact.HitCollider == null)
                return;

            CoopDestructibleProp prop = impact.HitCollider.GetComponentInParent<CoopDestructibleProp>();
            if (prop == null || !prop.IsAuthoritative)
                return;

            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(
                impact.WeaponId, impact.OverclockTier, impact.AmmoMod);

            prop.ApplyImpactDamage(
                impact.StructuralDamage,
                caliber.IsEnergyScorch,
                impact.Point,
                impact.Normal,
                out _,
                out _);
        }

        public void NotifyAuthoritativeStageChanged(
            CoopDestructibleProp prop,
            bool isExplosionDetonation,
            bool isArcShortCircuit)
        {
            if (prop == null)
                return;

            var packet = new DestructiblePropStatePacket(
                prop.PropNetId,
                prop.Stage,
                isExplosionDetonation,
                isArcShortCircuit);

            LastBroadcastPacket = packet;
            TotalAuthoritativeStageBroadcasts++;
            OnAuthoritativeStageChanged?.Invoke(packet);
        }

        public bool ApplyRemoteStagePacket(in DestructiblePropStatePacket packet)
        {
            if (!TryFindByNetId(packet.PropNetId, out CoopDestructibleProp prop))
                return false;

            prop.ApplyAuthoritativeStage(
                packet.StageEnum,
                packet.IsExplosionDetonation,
                packet.IsArcShortCircuit);
            TotalRemoteStagePacketsApplied++;
            return true;
        }

        public void ResetAllPropsForNewMatch()
        {
            for (int i = 0; i < _props.Length; i++)
            {
                if (_props[i] != null)
                    _props[i].ResetForNewMatch();
            }
            TotalAuthoritativeStageBroadcasts = 0;
            TotalRemoteStagePacketsApplied = 0;
        }
    }
}
