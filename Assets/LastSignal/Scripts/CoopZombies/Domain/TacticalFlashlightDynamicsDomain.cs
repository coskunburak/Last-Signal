using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct FlashlightSwayAngles
    {
        public readonly float PitchDegrees;
        public readonly float YawDegrees;

        public FlashlightSwayAngles(float pitchDegrees, float yawDegrees)
        {
            PitchDegrees = pitchDegrees;
            YawDegrees = yawDegrees;
        }
    }

    /// <summary>
    /// Pure C# deterministic solver for weapon-mounted tactical flashlight angular spring inertia,
    /// extreme-flick deviation clamping, breathing/walk micro-sway, and combat recoil kick.
    /// </summary>
    public struct TacticalFlashlightDynamicsState
    {
        public const float HipLagRate = 14.5f;
        public const float AdsLagRate = 26.0f;
        public const float RemoteLagRate = 18.0f;
        public const float HipMaxDeviationDegrees = 6.5f;
        public const float AdsMaxDeviationDegrees = 2.2f;
        public const float RemoteMaxDeviationDegrees = 12.0f;
        public const float RecoilDecayRate = 22.0f;
        public const float MaxRecoilPitchDegrees = 2.2f;
        public const float MaxRecoilYawDegrees = 0.85f;
        public const float MaxStepSeconds = 0.05f;
        public const float PhaseWrapPeriodSeconds = 2048.0f;

        private float _phaseSeconds;
        private float _recoilPitchDeg;
        private float _recoilYawDeg;

        public float RecoilPitchDegrees => _recoilPitchDeg;
        public float RecoilYawDegrees => _recoilYawDeg;

        public void Reset()
        {
            _phaseSeconds = 0f;
            _recoilPitchDeg = 0f;
            _recoilYawDeg = 0f;
        }

        public void TriggerRecoilKick(float pitchKickDegrees, float yawKickDegrees, bool reducedMotion)
        {
            float safePitch = SanitizeFinite(pitchKickDegrees);
            float safeYaw = SanitizeFinite(yawKickDegrees);
            float scale = reducedMotion ? 0.25f : 1.0f;

            _recoilPitchDeg = Clamp(_recoilPitchDeg + safePitch * scale, -MaxRecoilPitchDegrees, MaxRecoilPitchDegrees);
            _recoilYawDeg = Clamp(_recoilYawDeg + safeYaw * scale, -MaxRecoilYawDegrees, MaxRecoilYawDegrees);
        }

        public static float ResolveEffectiveLagRate(float adsAmount01, bool isRemotePlayer)
        {
            if (isRemotePlayer)
                return RemoteLagRate;

            return Lerp(HipLagRate, AdsLagRate, Clamp01(adsAmount01));
        }

        public static float ResolveMaxDeviationDegrees(float adsAmount01, bool isRemotePlayer)
        {
            if (isRemotePlayer)
                return RemoteMaxDeviationDegrees;

            return Lerp(HipMaxDeviationDegrees, AdsMaxDeviationDegrees, Clamp01(adsAmount01));
        }

        public static float ComputeSlerpAlpha(float dt, float lagRate)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return 0f;

            float clampedDt = dt > MaxStepSeconds ? MaxStepSeconds : dt;
            float safeRate = (float.IsNaN(lagRate) || float.IsInfinity(lagRate)) ? 1f : Math.Max(1f, lagRate);
            return Clamp01(1f - (float)Math.Exp(-safeRate * clampedDt));
        }

        public FlashlightSwayAngles StepAndEvaluateOffsets(
            float dt,
            float adsAmount01,
            float normalizedMoveSpeed01,
            bool reducedMotion)
        {
            float clampedDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                ? 0f
                : (dt > MaxStepSeconds ? MaxStepSeconds : dt);

            _phaseSeconds = (_phaseSeconds + clampedDt) % PhaseWrapPeriodSeconds;

            if (clampedDt > 0f)
            {
                float rDecay = (float)Math.Exp(-RecoilDecayRate * clampedDt);
                _recoilPitchDeg *= rDecay;
                _recoilYawDeg *= rDecay;

                if (Math.Abs(_recoilPitchDeg) < 0.001f)
                    _recoilPitchDeg = 0f;
                if (Math.Abs(_recoilYawDeg) < 0.001f)
                    _recoilYawDeg = 0f;
            }

            float swayPitch = 0f;
            float swayYaw = 0f;
            if (!reducedMotion)
            {
                float idlePitch = 0.11f * (float)Math.Sin(_phaseSeconds * 1.35f);
                float idleYaw = 0.09f * (float)Math.Cos(_phaseSeconds * 0.675f);

                float move = Clamp01(normalizedMoveSpeed01);
                float walkPitch = 0.42f * (float)Math.Sin(_phaseSeconds * 7.4f) * move;
                float walkYaw = 0.55f * (float)Math.Cos(_phaseSeconds * 3.7f) * move;

                float adsDamp = Lerp(1.0f, 0.15f, Clamp01(adsAmount01));
                swayPitch = (idlePitch + walkPitch) * adsDamp;
                swayYaw = (idleYaw + walkYaw) * adsDamp;
            }

            return new FlashlightSwayAngles(swayPitch + _recoilPitchDeg, swayYaw + _recoilYawDeg);
        }

        private static float SanitizeFinite(float value)
        {
            return (float.IsNaN(value) || float.IsInfinity(value)) ? 0f : value;
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
                return 0f;
            if (value >= 1f)
                return 1f;
            return value;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value) || value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * Clamp01(t);
        }
    }
}
