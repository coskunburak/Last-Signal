using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Drives secondary idle variations (Idle01_Break01 after prolonged stillness,
    /// and MilitaryIdle01 <-> Idle01 transitions during Intermission or calm periods).
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopIdleVariationDriver : MonoBehaviour
    {
        private readonly IdleVariationDomain _domain = new IdleVariationDomain();

        public bool IsRelaxedIdle => _domain.IsRelaxedIdle;

        private void OnDisable()
        {
            ResetState();
        }

        public void ResetState()
        {
            _domain.Reset();
        }

        public bool StepIdle(
            float dt,
            float horizontalSpeedMps,
            bool isGrounded,
            bool isCrouching,
            bool isProne,
            bool isAiming,
            bool isReloading,
            bool isInCombatAction,
            bool isDownedOrDead,
            bool isIntermission)
        {
            bool calm = horizontalSpeedMps <= 0.08f
                && isGrounded
                && !isCrouching
                && !isProne
                && !isAiming
                && !isReloading
                && !isInCombatAction
                && !isDownedOrDead;

            return _domain.Step(dt, calm, isIntermission);
        }
    }
}
