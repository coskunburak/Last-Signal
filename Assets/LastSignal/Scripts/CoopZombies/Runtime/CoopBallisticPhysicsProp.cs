using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Sleeping-by-default interactive Rigidbody prop reacting with calibrated kinetic momentum,
    /// anti-orbit velocity clamping, and automatic re-sleep after settling.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed class CoopBallisticPhysicsProp : MonoBehaviour
    {
        [SerializeField] private BallisticSurfaceKind _surfaceKind = BallisticSurfaceKind.Metal;
        [SerializeField] private float _impulseMultiplier = 1.0f;
        [SerializeField] private float _maxLinearSpeed = BallisticPropImpulseDomain.MaxPropLinearSpeedMps;
        [SerializeField] private bool _sleepOnStart = true;
        [SerializeField] private bool _playClatterAudioOnCollision = true;

        private Rigidbody _rb;
        private float _quietTimer;

        public BallisticSurfaceKind SurfaceKind => _surfaceKind;
        public Rigidbody Body => _rb;
        public bool PlayClatterAudioOnCollision => _playClatterAudioOnCollision;
        public int TotalImpulsesReceived { get; private set; }
        public float QuietAccumulatedSeconds => _quietTimer;

        private void Awake()
        {
            CacheAndConfigureBody();
        }

        private void Start()
        {
            if (_sleepOnStart && _rb != null && !_rb.isKinematic)
                _rb.Sleep();
        }

        private void FixedUpdate()
        {
            if (_rb == null || _rb.isKinematic || _rb.IsSleeping())
                return;

            ClampVelocities();
            StepSleepCheck(Time.fixedDeltaTime);
        }

        public void ConfigureProp(
            BallisticSurfaceKind surfaceKind,
            float massKg = 12f,
            float impulseMultiplier = 1.0f,
            bool sleepOnStart = true)
        {
            _surfaceKind = surfaceKind;
            _impulseMultiplier = Mathf.Max(0.05f, impulseMultiplier);
            _sleepOnStart = sleepOnStart;

            CacheAndConfigureBody();
            if (_rb != null)
            {
                _rb.mass = Mathf.Max(0.25f, massKg);
                if (sleepOnStart && !_rb.isKinematic)
                    _rb.Sleep();
            }
        }

        public void ApplyBallisticImpulse(
            Vector3 worldPoint,
            Vector3 incomingDirection,
            float rawImpulseNs,
            float energyRatio01,
            bool isRicochet)
        {
            CacheAndConfigureBody();
            if (_rb == null || _rb.isKinematic)
                return;

            float effImpulse = BallisticPropImpulseDomain.ComputeEffectiveImpulseNs(
                rawImpulseNs,
                energyRatio01,
                _rb.mass,
                _impulseMultiplier,
                isRicochet);

            if (effImpulse <= 0.0001f)
                return;

            Vector3 dir = incomingDirection.sqrMagnitude > 0.000001f
                ? incomingDirection.normalized
                : Vector3.forward;
            Vector3 impulseDir = (dir + Vector3.up * BallisticPropImpulseDomain.UpwardLiftBiasFactor).normalized;

            _rb.WakeUp();
            _rb.AddForceAtPosition(impulseDir * effImpulse, worldPoint, ForceMode.Impulse);
            ClampVelocities();

            _quietTimer = 0f;
            TotalImpulsesReceived++;
        }

        public bool StepSleepCheck(float dt)
        {
            if (_rb == null || _rb.isKinematic)
                return false;

            float linSpeed = _rb.linearVelocity.magnitude;
            float angSpeed = _rb.angularVelocity.magnitude;
            if (BallisticPropImpulseDomain.EvaluateShouldForceSleep(linSpeed, angSpeed, ref _quietTimer, dt))
            {
                _rb.linearVelocity = Vector3.zero;
                _rb.angularVelocity = Vector3.zero;
                _rb.Sleep();
                _quietTimer = 0f;
                return true;
            }

            return false;
        }

        private void CacheAndConfigureBody()
        {
            if (_rb == null)
                _rb = GetComponent<Rigidbody>();

            if (_rb != null)
            {
                _rb.interpolation = RigidbodyInterpolation.Interpolate;
                _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }
        }

        private void ClampVelocities()
        {
            if (_rb == null || _rb.isKinematic)
                return;

            float maxLin = Mathf.Max(0.5f, _maxLinearSpeed);
            Vector3 lin = _rb.linearVelocity;
            if (lin.sqrMagnitude > maxLin * maxLin)
                _rb.linearVelocity = lin.normalized * maxLin;

            float maxAng = BallisticPropImpulseDomain.MaxPropAngularSpeedRad;
            Vector3 ang = _rb.angularVelocity;
            if (ang.sqrMagnitude > maxAng * maxAng)
                _rb.angularVelocity = ang.normalized * maxAng;
        }
    }
}
