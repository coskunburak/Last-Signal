using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct WeaponSpringConfig
    {
        public readonly float Stiffness;
        public readonly float Damping;
        public readonly float KickBackZ;
        public readonly float KickPitchDegrees;
        public readonly float KickRollMaxDegrees;
        public readonly float AdsScaleFactor;
        public readonly float CameraPunchScale;

        public WeaponSpringConfig(
            float stiffness,
            float damping,
            float kickBackZ,
            float kickPitchDegrees,
            float kickRollMaxDegrees,
            float adsScaleFactor,
            float cameraPunchScale)
        {
            Stiffness = stiffness;
            Damping = damping;
            KickBackZ = kickBackZ;
            KickPitchDegrees = kickPitchDegrees;
            KickRollMaxDegrees = kickRollMaxDegrees;
            AdsScaleFactor = adsScaleFactor;
            CameraPunchScale = cameraPunchScale;
        }

        public static readonly WeaponSpringConfig Pistol = new WeaponSpringConfig(
            stiffness: 280f,
            damping: 26f,
            kickBackZ: -0.045f,
            kickPitchDegrees: 5.5f,
            kickRollMaxDegrees: 1.8f,
            adsScaleFactor: 0.45f,
            cameraPunchScale: 0.65f);

        public static readonly WeaponSpringConfig Revolver = new WeaponSpringConfig(
            stiffness: 230f,
            damping: 22f,
            kickBackZ: -0.068f,
            kickPitchDegrees: 9.5f,
            kickRollMaxDegrees: 2.5f,
            adsScaleFactor: 0.45f,
            cameraPunchScale: 0.95f);

        public static readonly WeaponSpringConfig Smg = new WeaponSpringConfig(
            stiffness: 320f,
            damping: 30f,
            kickBackZ: -0.038f,
            kickPitchDegrees: 4.2f,
            kickRollMaxDegrees: 1.6f,
            adsScaleFactor: 0.45f,
            cameraPunchScale: 0.70f);

        public static readonly WeaponSpringConfig AssaultRifle = new WeaponSpringConfig(
            stiffness: 250f,
            damping: 23f,
            kickBackZ: -0.060f,
            kickPitchDegrees: 7.0f,
            kickRollMaxDegrees: 2.2f,
            adsScaleFactor: 0.45f,
            cameraPunchScale: 1.00f);

        public static readonly WeaponSpringConfig Shotgun = new WeaponSpringConfig(
            stiffness: 190f,
            damping: 19f,
            kickBackZ: -0.095f,
            kickPitchDegrees: 13.5f,
            kickRollMaxDegrees: 3.2f,
            adsScaleFactor: 0.45f,
            cameraPunchScale: 1.35f);

        public static readonly WeaponSpringConfig Dmr = new WeaponSpringConfig(
            stiffness: 220f,
            damping: 21f,
            kickBackZ: -0.078f,
            kickPitchDegrees: 10.0f,
            kickRollMaxDegrees: 2.4f,
            adsScaleFactor: 0.45f,
            cameraPunchScale: 1.15f);

        public static readonly WeaponSpringConfig Wonder = new WeaponSpringConfig(
            stiffness: 240f,
            damping: 22f,
            kickBackZ: -0.055f,
            kickPitchDegrees: 6.0f,
            kickRollMaxDegrees: 2.0f,
            adsScaleFactor: 0.45f,
            cameraPunchScale: 0.90f);

        public static WeaponSpringConfig GetPresetForWeapon(WeaponId weaponId)
        {
            return GetPresetForWeapon(weaponId.Value);
        }

        public static WeaponSpringConfig GetPresetForWeapon(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId))
                return Pistol;

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase))
                return Pistol;
            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase))
                return Revolver;
            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.OrdinalIgnoreCase))
                return Smg;
            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.OrdinalIgnoreCase))
                return AssaultRifle;
            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase))
                return Shotgun;
            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.OrdinalIgnoreCase))
                return Dmr;
            if (string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase))
                return Wonder;

            return Pistol;
        }
    }

    /// <summary>
    /// 4-DOF zero-allocation damped harmonic oscillator for first-person weapon snap, settle,
    /// and landing/sprint inertia with sub-step stability up to dt = 0.05s.
    /// </summary>
    public sealed class WeaponRecoilSpringDomain
    {
        private const float MaxStepDt = 0.05f;
        private const float SubstepThresholdDt = 0.02f;
        private const float RestEpsilon = 1e-4f;
        private const float LandingSpringStiffness = 140f;
        private const float LandingSpringDamping = 18f;

        private float _posZ;
        private float _posY;
        private float _pitchDeg;
        private float _yawDeg;
        private float _rollDeg;

        private float _velZ;
        private float _velY;
        private float _velPitch;
        private float _velYaw;
        private float _velRoll;

        public float PosZ => _posZ;
        public float PosY => _posY;
        public float PitchDeg => _pitchDeg;
        public float YawDeg => _yawDeg;
        public float RollDeg => _rollDeg;

        public void ApplyShotImpulse(in WeaponSpringConfig cfg, float adsAmount01, float signedJitterNeg1To1)
        {
            float ads = adsAmount01 < 0f ? 0f : (adsAmount01 > 1f ? 1f : adsAmount01);
            float jitter = signedJitterNeg1To1 < -1f ? -1f : (signedJitterNeg1To1 > 1f ? 1f : signedJitterNeg1To1);

            float scale = 1f - (1f - cfg.AdsScaleFactor) * ads;
            _velZ += cfg.KickBackZ * scale * 28f;
            _velPitch += cfg.KickPitchDegrees * scale * 22f;
            _velRoll += cfg.KickRollMaxDegrees * jitter * scale * 18f;
            _velYaw += cfg.KickRollMaxDegrees * 0.45f * jitter * scale * 14f;
        }

        public void ApplyLandingDip(float verticalImpactSpeed)
        {
            float impact = Math.Abs(verticalImpactSpeed);
            if (float.IsNaN(impact) || float.IsInfinity(impact) || impact < 0.5f)
                return;

            if (_velY > 0f)
                _velY = 0f;

            float norm = Math.Min(1f, impact / 8.5f);
            _velY -= 1.05f * norm;
        }

        public void ApplyJumpTakeoffLift()
        {
            _velY += 0.35f;
        }

        public void ApplySprintTransitionRoll(bool enteringSprint)
        {
            float sign = enteringSprint ? -1f : 1f;
            _velRoll += sign * 64f;
        }

        public void Step(float dt, in WeaponSpringConfig cfg)
        {
            if (dt <= 0f || float.IsNaN(dt) || float.IsInfinity(dt))
                return;

            float clamped = dt > MaxStepDt ? MaxStepDt : dt;
            int steps = clamped > SubstepThresholdDt ? 2 : 1;
            float h = clamped / steps;

            for (int i = 0; i < steps; i++)
            {
                StepAxis(ref _posZ, ref _velZ, cfg.Stiffness, cfg.Damping, h);
                StepAxis(ref _pitchDeg, ref _velPitch, cfg.Stiffness, cfg.Damping, h);
                StepAxis(ref _yawDeg, ref _velYaw, cfg.Stiffness, cfg.Damping, h);
                StepAxis(ref _rollDeg, ref _velRoll, cfg.Stiffness, cfg.Damping, h);
                StepAxis(ref _posY, ref _velY, LandingSpringStiffness, LandingSpringDamping, h);
            }

            _posY = Clamp(_posY, -0.045f, 0.035f);
            _posZ = Clamp(_posZ, -0.22f, 0.12f);
            _pitchDeg = Clamp(_pitchDeg, -20f, 32f);
            _yawDeg = Clamp(_yawDeg, -18f, 18f);
            _rollDeg = Clamp(_rollDeg, -22f, 22f);
        }

        public void Reset()
        {
            _posZ = 0f;
            _posY = 0f;
            _pitchDeg = 0f;
            _yawDeg = 0f;
            _rollDeg = 0f;

            _velZ = 0f;
            _velY = 0f;
            _velPitch = 0f;
            _velYaw = 0f;
            _velRoll = 0f;
        }

        private static void StepAxis(ref float x, ref float v, float k, float c, float h)
        {
            float a = -k * x - c * v;
            v += a * h;
            x += v * h;

            if (Math.Abs(x) < RestEpsilon && Math.Abs(v) < RestEpsilon)
            {
                x = 0f;
                v = 0f;
            }
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
