using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Tactical Dodge/Roll (X) controller:
    /// Drives full 3P roll displacement and triggers 3P Roll01 animation, while keeping the
    /// 1P camera strictly comfortable (downward eye dip + bounded <= 12 deg lateral tilt; NEVER 360 deg).
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopTacticalRollController : MonoBehaviour
    {
        private readonly TacticalRollDomain _domain = new TacticalRollDomain();
        private Vector3 _lockedRollDirection = Vector3.forward;
        private TacticalRollSnapshot _lastSnapshot;

        public TacticalRollDomain Domain => _domain;
        public bool IsRolling => _domain.IsRolling;
        public float RollProgress01 => _lastSnapshot.Progress01;
        public float CameraEyeDipOffsetMeters => _lastSnapshot.CameraEyeDipOffsetMeters;
        public float CameraTiltRollDegrees => _lastSnapshot.CameraTiltRollDegrees;
        public float CameraPitchNodDegrees => _lastSnapshot.IsRolling
            ? (8.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(_lastSnapshot.Progress01)))
            : 0f;
        public float TiltDirectionSign => _lastSnapshot.CameraTiltRollDegrees < -0.01f ? -1f : 1f;

        private void OnDisable()
        {
            ResetState();
        }

        public void ResetState()
        {
            _domain.Reset();
            _lockedRollDirection = Vector3.forward;
            _lastSnapshot = default;
        }

        public bool TryStartRoll(
            Vector3 wishDir,
            Vector3 playerForward,
            Vector3 playerRight,
            CoopStaminaDomain stamina,
            bool isGrounded,
            bool isDowned,
            bool isDead,
            bool isSliding)
        {
            if (stamina != null && !stamina.CanSpend(TacticalRollDomain.RollStaminaCost))
                return false;

            Vector3 dir = wishDir;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = playerForward;
                dir.y = 0f;
            }
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.forward;

            float lateralDot = Vector3.Dot(dir, playerRight);
            if (!_domain.TryStartRoll(isGrounded, isDowned, isDead, isSliding, lateralDot))
                return false;

            if (stamina != null && !stamina.TrySpend(TacticalRollDomain.RollStaminaCost))
            {
                _domain.CancelRoll();
                return false;
            }

            _lockedRollDirection = dir;
            _lastSnapshot = _domain.Step(0f);
            return true;
        }

        public void CancelRoll()
        {
            _domain.CancelRoll();
            _lastSnapshot = default;
        }

        public TacticalRollSnapshot StepRoll(float dt, float baseWalkSpeed, out Vector3 rollVelocity)
        {
            _lastSnapshot = _domain.Step(dt);
            if (_lastSnapshot.IsRolling)
                rollVelocity = _lockedRollDirection * (baseWalkSpeed * _lastSnapshot.SpeedMultiplier);
            else
                rollVelocity = Vector3.zero;
            return _lastSnapshot;
        }
    }
}
