using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Data-driven per-weapon tuning profile for S-CHAR-02 procedural FPS motion:
    /// Hip/ADS framing, idle breathing, walk bob, sprint cant, jump/land dip,
    /// mouse look sway, recoil kick, 5-stage reload, and [V] melee strike.
    /// </summary>
    [CreateAssetMenu(menuName = "Last Signal/Coop Zombies/ViewModel Motion Profile", fileName = "VMP_Weapon")]
    public sealed class ViewModelMotionProfile : ScriptableObject
    {
        [Header("Hip & ADS Framing")]
        public Vector3 HipPositionOffset = new Vector3(0.19f, -0.17f, 0.40f);
        public Vector3 HipRotationEuler = Vector3.zero;
        [Range(0.10f, 0.45f)] public float AdsEyeReliefDistance = 0.24f;
        public Vector3 AdsPositionOffset = Vector3.zero;
        public Vector3 AdsRotationEuler = Vector3.zero;
        [Range(4f, 35f)] public float AdsSpringFrequencyHz = 14f;
        [Range(0.4f, 1.5f)] public float AdsSpringDamping = 0.95f;
        [Range(0.05f, 0.6f)] public float AdsMotionMultiplier = 0.18f;

        [Header("Idle Breathing")]
        [Range(0.5f, 4f)] public float IdleBreathFrequencyHz = 1.6f;
        [Range(0f, 0.01f)] public float IdleBreathVerticalAmplitude = 0.0022f;
        [Range(0f, 3f)] public float IdleBreathRollDegrees = 0.35f;

        [Header("Walk Figure-8 Bob")]
        [Range(4f, 18f)] public float WalkBobFrequencyHz = 9.2f;
        [Range(0f, 0.04f)] public float WalkBobHorizontalAmplitude = 0.011f;
        [Range(0f, 0.04f)] public float WalkBobVerticalAmplitude = 0.012f;
        [Range(0f, 6f)] public float WalkBobRollDegrees = 1.1f;
        [Range(1f, 12f)] public float WalkReferenceSpeedMps = 5.4f;

        [Header("Sprint Tactical Cant")]
        public Vector3 SprintPositionOffset = new Vector3(-0.045f, -0.055f, -0.030f);
        public Vector3 SprintRotationEuler = new Vector3(-18f, 26f, -10f);
        [Range(6f, 22f)] public float SprintBobFrequencyHz = 13.5f;
        [Range(0f, 0.05f)] public float SprintSwayAmplitude = 0.016f;
        [Range(4f, 25f)] public float SprintSpringFrequencyHz = 11f;
        [Range(0.4f, 1.4f)] public float SprintSpringDamping = 0.88f;

        [Header("Jump & Landing Weight Dip")]
        [Range(0f, 1.5f)] public float JumpLiftVelocity = 0.32f;
        [Range(0f, 0.05f)] public float LandDipScale = 0.014f;
        [Range(0.01f, 0.12f)] public float MaxLandDipMeters = 0.055f;
        [Range(0f, 15f)] public float LandPitchDegrees = 4.5f;
        [Range(4f, 30f)] public float VerticalSpringFrequencyHz = 13f;
        [Range(0.3f, 1.2f)] public float VerticalSpringDamping = 0.68f;

        [Header("Mouse Look Sway & Aim Drag")]
        [Range(0f, 0.01f)] public float SwayPositionScale = 0.0016f;
        [Range(0.005f, 0.08f)] public float MaxSwayPosition = 0.022f;
        [Range(0f, 1f)] public float SwayYawScale = 0.15f;
        [Range(0f, 1f)] public float SwayPitchScale = 0.11f;
        [Range(0.5f, 12f)] public float MaxSwayYawDegrees = 3.5f;
        [Range(0.5f, 12f)] public float MaxSwayPitchDegrees = 2.6f;
        [Range(0f, 8f)] public float StrafeRollDegrees = 2.4f;
        [Range(4f, 30f)] public float SwaySpringFrequencyHz = 12f;
        [Range(0.4f, 1.4f)] public float SwaySpringDamping = 0.82f;

        [Header("Fire Recoil Kick")]
        public float RecoilKickBackVelocity = -2.4f;
        public float RecoilKickUpVelocity = 0.45f;
        public float RecoilPitchVelocity = 95f;
        public float RecoilYawRandomVelocity = 18f;
        public float RecoilRollRandomVelocity = 34f;
        [Range(0.1f, 1f)] public float RecoilAdsScale = 0.55f;
        [Range(6f, 40f)] public float RecoilPosSpringFrequencyHz = 16f;
        [Range(0.3f, 1.2f)] public float RecoilPosSpringDamping = 0.60f;
        [Range(6f, 40f)] public float RecoilRotSpringFrequencyHz = 16f;
        [Range(0.3f, 1.2f)] public float RecoilRotSpringDamping = 0.58f;

        [Header("5-Stage Reload (READY -> LOCK -> MAG OUT -> MAG IN -> CHAMBER)")]
        [Range(4f, 30f)] public float ReloadSpringFrequencyHz = 13f;
        [Range(0.4f, 1.3f)] public float ReloadSpringDamping = 0.85f;
        public Vector3 ReloadLockPosOffset = new Vector3(0.010f, -0.042f, -0.015f);
        public Vector3 ReloadLockEuler = new Vector3(10f, -8f, 16f);
        public Vector3 ReloadMagOutPosOffset = new Vector3(-0.020f, -0.092f, -0.025f);
        public Vector3 ReloadMagOutEuler = new Vector3(20f, -14f, 28f);
        public Vector3 MagOutHandPullOffset = new Vector3(0f, -0.14f, -0.02f);
        public Vector3 MagOutReleaseJoltVelocity = new Vector3(0f, -0.18f, -0.08f);
        public Vector3 ReloadMagInPosOffset = new Vector3(-0.005f, -0.060f, -0.015f);
        public Vector3 ReloadMagInEuler = new Vector3(12f, -9f, 20f);
        public Vector3 MagInSeatImpulseVelocity = new Vector3(0f, 0.28f, 0.04f);
        public Vector3 ReloadChamberPosOffset = new Vector3(0.006f, -0.028f, -0.018f);
        public Vector3 ReloadChamberEuler = new Vector3(6f, -5f, 10f);
        public Vector3 ChamberHandStartLocalOffset = new Vector3(-0.020f, 0.055f, 0.030f);
        public Vector3 ChamberHandRackDelta = new Vector3(0f, 0f, -0.065f);

        [Header("Melee [V] Strike Arc")]
        [Range(0.15f, 0.8f)] public float MeleeDurationSeconds = 0.34f;
        public Vector3 MeleeWindupPosOffset = new Vector3(0.045f, 0.025f, -0.055f);
        public Vector3 MeleeWindupEuler = new Vector3(-14f, 18f, -16f);
        public Vector3 MeleeStrikePosOffset = new Vector3(-0.08f, -0.04f, 0.18f);
        public Vector3 MeleeStrikeEuler = new Vector3(22f, -34f, 28f);
        public Vector3 MeleeImpactKickVelocity = new Vector3(0f, -0.12f, 0.45f);
        [Range(6f, 35f)] public float MeleeRecoverySpringFrequencyHz = 16f;
        [Range(0.4f, 1.3f)] public float MeleeRecoverySpringDamping = 0.72f;

        [Header("S-CHAR-05.1 Ready-or-Not Physical Gait & Heel-Strike Cadence")]
        [Range(0.5f, 3.5f)] public float StrideLengthWalk = 2.30f;
        [Range(0.8f, 4.5f)] public float StrideLengthSprint = 2.80f;
        [Range(0.5f, 2.5f)] public float StrideLengthCrouch = 1.75f;
        [Range(0f, 0.05f)] public float GaitWeaponBobAmpX = 0.012f;
        [Range(0f, 0.05f)] public float GaitWeaponBobAmpY = 0.014f;
        [Range(0f, 8f)] public float GaitWeaponRollAmpDeg = 1.6f;
        [Range(0f, 6f)] public float GaitWeaponPitchAmpDeg = 1.2f;
        [Range(0f, 0.35f)] public float GaitWeaponPhaseLagCycles = 0.14f;
        [Range(4f, 18f)] public float GaitWeaponSpringFrequencyHz = 8.5f;
        [Range(0.45f, 1.1f)] public float GaitWeaponSpringDamping = 0.70f;
        public Vector3 HeelStrikeImpulsePos = new Vector3(0f, -0.008f, -0.003f);
        public Vector3 HeelStrikeImpulseRot = new Vector3(1.2f, 0f, 0f);
        [Range(0f, 10f)] public float StrafeBankMaxDeg = 2.8f;
        [Range(0f, 2f)] public float MomentumPitchGain = 0.18f;
        [Range(0f, 0.03f)] public float GaitAccelInertiaZMax = 0.010f;
        [Range(0f, 0.025f)] public float GaitBrakeDipYMax = 0.006f;
        [Range(0.5f, 3f)] public float LookLagMultiplier = 1.0f;

        [Header("S-CHAR-05.1 Camera Head-Bob Cadence")]
        [Range(0f, 0.08f)] public float GaitCameraBobAmpY = 0.032f;
        [Range(0f, 0.05f)] public float GaitCameraBobAmpX = 0.018f;
        [Range(0f, 2.5f)] public float GaitCameraRollAmpDeg = 0.78f;
        [Range(0f, 2.5f)] public float GaitCameraPitchAmpDeg = 0.55f;
        [Range(0f, 3.0f)] public float GaitCameraStrafeRollDeg = 1.20f;

        [Header("S-CHAR-05 Muzzle-Projected Physical Crosshair")]
        [Range(0.005f, 0.15f)] public float CrosshairDeadzoneRadiusNorm = 0.040f;
        [Range(4f, 35f)] public float CrosshairSmoothHz = 14.0f;
        [Range(0f, 1f)] public float MuzzleAimWeight = 0.85f;
        [Range(2f, 24f)] public float CrosshairBaseSpreadPixels = 8.0f;
        [Range(0f, 36f)] public float CrosshairMoveSpreadPixels = 14.0f;
        [Range(0f, 48f)] public float CrosshairAirSpreadPixels = 22.0f;
        [Range(16f, 128f)] public float CrosshairMaxSpreadPixels = 64.0f;

        public GaitCadenceConfig BuildGaitCadenceConfig()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            cfg.StrideLengthWalk = StrideLengthWalk;
            cfg.StrideLengthSprint = StrideLengthSprint;
            cfg.StrideLengthCrouch = StrideLengthCrouch;
            cfg.ReferenceWalkSpeedMps = WalkReferenceSpeedMps;
            cfg.TacticalWalkSpeedMps = GaitCadenceSolver.TacticalWalkSpeedMps;

            cfg.WeaponBobAmpX = GaitWeaponBobAmpX;
            cfg.WeaponBobAmpY = GaitWeaponBobAmpY;
            cfg.WeaponRollAmpDeg = GaitWeaponRollAmpDeg;
            cfg.WeaponPitchAmpDeg = GaitWeaponPitchAmpDeg;
            cfg.WeaponSprintBobAmpX = SprintSwayAmplitude;
            cfg.WeaponSprintBobAmpY = SprintSwayAmplitude * 0.85f;
            cfg.WeaponSprintRollAmpDeg = Mathf.Max(GaitWeaponRollAmpDeg * 1.6f, 2.4f);
            cfg.WeaponPhaseLagCycles = GaitWeaponPhaseLagCycles;

            cfg.CameraBobAmpY = GaitCameraBobAmpY;
            cfg.CameraBobAmpX = GaitCameraBobAmpX;
            cfg.CameraRollAmpDeg = GaitCameraRollAmpDeg;
            cfg.CameraPitchAmpDeg = GaitCameraPitchAmpDeg;
            cfg.CameraStrafeRollDeg = GaitCameraStrafeRollDeg;

            cfg.StrafeBankMaxDeg = StrafeBankMaxDeg;
            cfg.MomentumPitchGain = MomentumPitchGain;
            cfg.AccelInertiaZMax = GaitAccelInertiaZMax;
            cfg.BrakeDipYMax = GaitBrakeDipYMax;
            return cfg;
        }

        public CrosshairProjectionConfig BuildCrosshairProjectionConfig()
        {
            return new CrosshairProjectionConfig
            {
                MaxDeadzoneRadiusNorm = CrosshairDeadzoneRadiusNorm,
                BaseSpreadPixels = CrosshairBaseSpreadPixels,
                MoveSpreadPixels = CrosshairMoveSpreadPixels,
                AirSpreadPixels = CrosshairAirSpreadPixels,
                MaxTotalSpreadPixels = CrosshairMaxSpreadPixels
            };
        }
    }
}
