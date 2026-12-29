using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Computes 3P Turn-in-Place yaw lag (+-45 deg threshold) when stationary
    /// and applies visual-only yaw offset to ThirdPersonBodyRoot without altering 1P look or root transform.
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopTurnInPlaceDriver : MonoBehaviour
    {
        private readonly TurnInPlaceDomain _domain = new TurnInPlaceDomain();

        public float VisualYawLagDegrees => _domain.VisualYawLagDegrees;
        public float TurnAngleParamDegrees => _domain.TurnAngleParamDegrees;
        public int ActiveTurnDirection => _domain.ActiveTurnDirection;

        private void OnDisable()
        {
            ResetState();
        }

        public void ResetState()
        {
            _domain.Reset(transform.eulerAngles.y);
        }

        public void StepTurn(
            float cameraYawDeg,
            float horizontalSpeedMps,
            bool canTurnInPlace,
            float dt,
            Transform thirdPersonVisualRoot = null)
        {
            _domain.Step(cameraYawDeg, horizontalSpeedMps, canTurnInPlace, dt);
            if (thirdPersonVisualRoot != null)
                thirdPersonVisualRoot.localRotation = Quaternion.Euler(0f, _domain.VisualYawLagDegrees, 0f);
        }
    }
}
