using System;
using LastSignal.CoopZombies.Domain;
using Unity.Cinemachine;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S034A pre-warmed 3D world-space Cinemachine Impulse director.
    /// Broadcasts distance-attenuated 6D shockwaves directly into <see cref="CinemachineImpulseManager"/>
    /// with zero runtime GameObject spawns and zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopSpatialCameraImpulseDirector : MonoBehaviour
    {
        private static CoopSpatialCameraImpulseDirector _instance;
        private static CoopCameraDynamicsPresenter _activePresenter;

        [SerializeField] private bool _useSpatialImpulse = true;
        [SerializeField] private Transform _fallbackListener;

        private readonly SpatialTraumaImpulseDomain _domain = new SpatialTraumaImpulseDomain();
        private readonly CinemachineImpulseDefinition[] _profiles =
            new CinemachineImpulseDefinition[SpatialTraumaImpulseDomain.KindCount];

        private bool _profilesInitialized;

        public static event Action<SpatialImpulseKind, Vector3> ImpulseTriggered;

        public static CoopSpatialCameraImpulseDirector Instance => _instance;

        public bool UseSpatialImpulse
        {
            get => _useSpatialImpulse;
            set => _useSpatialImpulse = value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _activePresenter = null;
            ImpulseTriggered = null;
        }

        public static void RegisterPresenter(CoopCameraDynamicsPresenter presenter)
        {
            if (presenter != null)
                _activePresenter = presenter;
        }

        public static void UnregisterPresenter(CoopCameraDynamicsPresenter presenter)
        {
            if (_activePresenter == presenter)
                _activePresenter = null;
        }

        public static bool TryTrigger(SpatialImpulseKind kind, Vector3 worldPos)
        {
            return TryTrigger(kind, worldPos, Vector3.zero);
        }

        public static bool TryTrigger(SpatialImpulseKind kind, Vector3 worldPos, Vector3 optionalDirection)
        {
            if (_instance == null || !_instance.isActiveAndEnabled)
                return false;

            return _instance.TriggerWorldImpulse(kind, worldPos, optionalDirection);
        }

        public static void ClearAllImpulses()
        {
            CinemachineImpulseManager.Instance?.Clear();
            _instance?._domain.Reset();
        }

        private void Awake()
        {
            EnsureProfilesInitialized();
        }

        private void OnEnable()
        {
            _instance = this;
            EnsureProfilesInitialized();
        }

        private void OnDisable()
        {
            ClearActiveImpulsesInternal();
            if (_instance == this)
                _instance = null;
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
        }

        public void ResetMatchState()
        {
            ClearActiveImpulsesInternal();
        }

        public bool TriggerWorldImpulse(SpatialImpulseKind kind, Vector3 worldPos, Vector3 optionalDirection = default)
        {
            if (!_useSpatialImpulse || !isActiveAndEnabled)
                return false;

            int index = (int)kind;
            if (index < 0 || index >= SpatialTraumaImpulseDomain.KindCount)
                return false;

            if (!IsFinite(worldPos))
                return false;

            EnsureProfilesInitialized();

            Vector3 listenerPos = Vector3.zero;
            float distanceMeters = 0f;
            float motionScale = 1f;
            float adsAmount = 0f;
            bool hasListener = false;

            if (_activePresenter != null && _activePresenter.isActiveAndEnabled)
            {
                listenerPos = _activePresenter.SampleWorldPosition;
                distanceMeters = Vector3.Distance(worldPos, listenerPos);
                motionScale = _activePresenter.CameraMotionScale;
                adsAmount = _activePresenter.CurrentAdsAmount;
                hasListener = true;
            }
            else if (_fallbackListener != null)
            {
                listenerPos = _fallbackListener.position;
                distanceMeters = Vector3.Distance(worldPos, listenerPos);
                hasListener = true;
            }

            float gain = _domain.ComputeAttenuatedGain(kind, distanceMeters, motionScale, adsAmount, Time.time);
            if (gain <= 0f)
                return false;

            Vector3 direction = ResolveImpulseDirection(kind, worldPos, listenerPos, hasListener, optionalDirection);
            Vector3 velocity = direction * (gain * GetVelocityScale(kind));

            CinemachineImpulseDefinition profile = _profiles[index];
            if (profile == null)
                return false;

            profile.CreateEvent(worldPos, velocity);
            ImpulseTriggered?.Invoke(kind, worldPos);
            return true;
        }

        private void EnsureProfilesInitialized()
        {
            if (_profilesInitialized)
                return;

            for (int i = 0; i < SpatialTraumaImpulseDomain.KindCount; i++)
            {
                SpatialImpulseKind kind = (SpatialImpulseKind)i;
                SpatialImpulseSpec spec = SpatialTraumaImpulseDomain.GetSpec(kind);

                _profiles[i] = new CinemachineImpulseDefinition
                {
                    ImpulseChannel = 1,
                    ImpulseShape = ResolveShape(kind),
                    ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Dissipating,
                    ImpulseDuration = spec.DurationSeconds,
                    DissipationDistance = spec.MaxRadiusMeters,
                    DissipationRate = 0.25f
                };
            }

            _profilesInitialized = true;
        }

        private void ClearActiveImpulsesInternal()
        {
            CinemachineImpulseManager.Instance?.Clear();
            _domain.Reset();
        }

        private static CinemachineImpulseDefinition.ImpulseShapes ResolveShape(SpatialImpulseKind kind)
        {
            switch (kind)
            {
                case SpatialImpulseKind.FragExplosion:
                    return CinemachineImpulseDefinition.ImpulseShapes.Explosion;
                case SpatialImpulseKind.MolotovIgnition:
                case SpatialImpulseKind.BarricadePlankSlam:
                    return CinemachineImpulseDefinition.ImpulseShapes.Bump;
                case SpatialImpulseKind.ZombieHeavyHit:
                case SpatialImpulseKind.BarricadePlankTear:
                    return CinemachineImpulseDefinition.ImpulseShapes.Recoil;
                case SpatialImpulseKind.SignalHuskRoar:
                case SpatialImpulseKind.HowlerScream:
                case SpatialImpulseKind.ExfilArrivalRumble:
                default:
                    return CinemachineImpulseDefinition.ImpulseShapes.Rumble;
            }
        }

        private static float GetVelocityScale(SpatialImpulseKind kind)
        {
            switch (kind)
            {
                case SpatialImpulseKind.FragExplosion:
                    return 0.22f;
                case SpatialImpulseKind.MolotovIgnition:
                    return 0.18f;
                case SpatialImpulseKind.SignalHuskRoar:
                    return 0.20f;
                case SpatialImpulseKind.HowlerScream:
                    return 0.16f;
                case SpatialImpulseKind.ZombieHeavyHit:
                    return 0.24f;
                case SpatialImpulseKind.ExfilArrivalRumble:
                    return 0.14f;
                case SpatialImpulseKind.BarricadePlankSlam:
                    return 0.15f;
                case SpatialImpulseKind.BarricadePlankTear:
                    return 0.19f;
                default:
                    return 0.15f;
            }
        }

        private static Vector3 ResolveImpulseDirection(
            SpatialImpulseKind kind,
            Vector3 worldPos,
            Vector3 listenerPos,
            bool hasListener,
            Vector3 optionalDirection)
        {
            if (IsFinite(optionalDirection) && optionalDirection.sqrMagnitude > 0.0001f)
                return optionalDirection.normalized;

            if (hasListener && (listenerPos - worldPos).sqrMagnitude > 0.0001f)
            {
                Vector3 radial = (listenerPos - worldPos).normalized;
                if (kind == SpatialImpulseKind.FragExplosion)
                    return (radial * 0.75f + Vector3.up * 0.65f).normalized;

                return (radial * 0.5f + Vector3.down * 0.866f).normalized;
            }

            switch (kind)
            {
                case SpatialImpulseKind.FragExplosion:
                    return new Vector3(0.2f, 0.96f, -0.2f).normalized;
                case SpatialImpulseKind.ZombieHeavyHit:
                    return new Vector3(-0.6f, -0.5f, -0.62f).normalized;
                default:
                    return Vector3.down;
            }
        }

        private static bool IsFinite(Vector3 value)
        {
            return !(float.IsNaN(value.x) || float.IsInfinity(value.x) ||
                     float.IsNaN(value.y) || float.IsInfinity(value.y) ||
                     float.IsNaN(value.z) || float.IsInfinity(value.z));
        }
    }
}
