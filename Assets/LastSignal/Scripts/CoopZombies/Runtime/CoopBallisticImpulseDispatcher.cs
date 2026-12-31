using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC IBallisticSurfaceImpactListener applying caliber kinetic momentum
    /// onto CoopBallisticPhysicsProp or generic non-kinematic dynamic Rigidbody props.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopBallisticImpulseDispatcher : MonoBehaviour, IBallisticSurfaceImpactListener
    {
        public static CoopBallisticImpulseDispatcher Instance { get; private set; }

        public int TotalImpulsesDispatched { get; private set; }
        public float LastDispatchedImpulseNs { get; private set; }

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
            CoopBallisticProjectilePool.Instance?.RegisterImpactListener(this);
        }

        private void OnDisable()
        {
            CoopBallisticProjectilePool.Instance?.UnregisterImpactListener(this);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void ResetTelemetry()
        {
            TotalImpulsesDispatched = 0;
            LastDispatchedImpulseNs = 0f;
        }

        public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            Rigidbody rb = impact.AttachedRigidbody;
            if (rb == null || rb.isKinematic)
                return;

            bool isRicochet = impact.Role == BallisticImpactRole.RicochetGouge;
            if (rb.TryGetComponent<CoopBallisticPhysicsProp>(out CoopBallisticPhysicsProp prop))
            {
                prop.ApplyBallisticImpulse(
                    impact.Point,
                    impact.IncomingDirection,
                    impact.ImpulseNs,
                    impact.EnergyRatio01,
                    isRicochet);
                TotalImpulsesDispatched++;
                LastDispatchedImpulseNs = impact.ImpulseNs;
                return;
            }

            if (impact.HitCollider != null &&
                (impact.HitCollider.GetComponentInParent<CoopZombieAgent>() != null ||
                 impact.HitCollider.GetComponentInParent<CharacterController>() != null))
            {
                return;
            }

            float effImpulse = BallisticPropImpulseDomain.ComputeEffectiveImpulseNs(
                impact.ImpulseNs,
                impact.EnergyRatio01,
                rb.mass,
                propImpulseMultiplier: 1.0f,
                isRicochet);

            if (effImpulse <= 0.0001f)
                return;

            Vector3 dir = impact.IncomingDirection.sqrMagnitude > 0.000001f
                ? impact.IncomingDirection.normalized
                : Vector3.forward;
            Vector3 impulseDir = (dir + Vector3.up * BallisticPropImpulseDomain.UpwardLiftBiasFactor).normalized;

            rb.WakeUp();
            rb.AddForceAtPosition(impulseDir * effImpulse, impact.Point, ForceMode.Impulse);

            float maxLin = BallisticPropImpulseDomain.MaxPropLinearSpeedMps;
            Vector3 lin = rb.linearVelocity;
            if (lin.sqrMagnitude > maxLin * maxLin)
                rb.linearVelocity = lin.normalized * maxLin;

            float maxAng = BallisticPropImpulseDomain.MaxPropAngularSpeedRad;
            Vector3 ang = rb.angularVelocity;
            if (ang.sqrMagnitude > maxAng * maxAng)
                rb.angularVelocity = ang.normalized * maxAng;

            TotalImpulsesDispatched++;
            LastDispatchedImpulseNs = effImpulse;
        }
    }
}
