using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// New Input System asymmetric gamepad haptics driver for S-FEEL-01.
    /// Zero-GC steady-state execution with fail-safe zeroing on expiry, pause, focus loss, and teardown.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDamageHapticsDriver : MonoBehaviour
    {
        private Gamepad _activeGamepad;
        private bool _isRumbling;
        private float _remainingDuration;
        private float _activeLeftMotor;
        private float _activeRightMotor;
        private int _lastUpdateFrame = -1;

        public bool IsRumbling => _isRumbling;
        public float RemainingDuration => _remainingDuration;
        public float ActiveLeftMotor => _activeLeftMotor;
        public float ActiveRightMotor => _activeRightMotor;

        private void Update()
        {
            if (_lastUpdateFrame == Time.frameCount)
                return;
            _lastUpdateFrame = Time.frameCount;

            TickHaptics(Time.deltaTime);
        }

        private void OnDisable()
        {
            StopRumbleImmediate();
        }

        private void OnDestroy()
        {
            StopRumbleImmediate();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
                StopRumbleImmediate();
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
                StopRumbleImmediate();
        }

#if LS_HAS_NGO
        public void NotifyNetworkDespawn()
        {
            StopRumbleImmediate();
        }
#endif

        public void TriggerDamageRumble(float leftMotorWeight, float rightMotorWeight, float durationSec)
        {
            if (float.IsNaN(durationSec) || float.IsInfinity(durationSec) || durationSec <= 0f)
                return;

            float left = float.IsNaN(leftMotorWeight) || float.IsInfinity(leftMotorWeight)
                ? 0f
                : Mathf.Clamp01(leftMotorWeight);
            float right = float.IsNaN(rightMotorWeight) || float.IsInfinity(rightMotorWeight)
                ? 0f
                : Mathf.Clamp01(rightMotorWeight);
            float duration = Mathf.Clamp(durationSec, 0.01f, 1.0f);

            _isRumbling = true;
            _remainingDuration = duration;
            _activeLeftMotor = left;
            _activeRightMotor = right;

            Gamepad pad = Gamepad.current;
            if (pad != null && pad.added)
            {
                if (_activeGamepad != null && !ReferenceEquals(_activeGamepad, pad) && _activeGamepad.added)
                    _activeGamepad.SetMotorSpeeds(0f, 0f);

                _activeGamepad = pad;
                pad.SetMotorSpeeds(left, right);
            }
        }

        public void TickHaptics(float dt)
        {
            if (!_isRumbling)
                return;

            float clampedDt = (float.IsNaN(dt) || float.IsInfinity(dt))
                ? 0f
                : Mathf.Clamp(dt, 0f, HitSlowState.MaxStepSeconds);

            _remainingDuration -= clampedDt;
            if (_remainingDuration <= 0f)
                StopRumbleImmediate();
        }

        public void StopRumbleImmediate()
        {
            if (_activeGamepad != null && _activeGamepad.added)
                _activeGamepad.SetMotorSpeeds(0f, 0f);

            Gamepad currentPad = Gamepad.current;
            if (currentPad != null && !ReferenceEquals(currentPad, _activeGamepad) && currentPad.added)
                currentPad.SetMotorSpeeds(0f, 0f);

            _activeGamepad = null;
            _isRumbling = false;
            _remainingDuration = 0f;
            _activeLeftMotor = 0f;
            _activeRightMotor = 0f;
        }
    }
}
