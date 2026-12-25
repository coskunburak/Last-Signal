using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Zero-allocation output channels for camera FOV expansion, strafe/slide roll,
    /// slide eye dip, and locomotion headbob amplitude.
    /// </summary>
    public readonly struct CameraDynamicsTarget
    {
        public readonly float TargetFovDegrees;
        public readonly float DynamicFovOffsetDegrees;
        public readonly float TargetRollDegrees;
        public readonly float StrafeRollDegrees;
        public readonly float SlideRollDegrees;
        public readonly float EyeDipOffsetMeters;
        public readonly float HeadbobAmplitudeMeters;

        public CameraDynamicsTarget(
            float targetFovDegrees,
            float dynamicFovOffsetDegrees,
            float targetRollDegrees,
            float strafeRollDegrees,
            float slideRollDegrees,
            float eyeDipOffsetMeters,
            float headbobAmplitudeMeters)
        {
            TargetFovDegrees = targetFovDegrees;
            DynamicFovOffsetDegrees = dynamicFovOffsetDegrees;
            TargetRollDegrees = targetRollDegrees;
            StrafeRollDegrees = strafeRollDegrees;
            SlideRollDegrees = slideRollDegrees;
            EyeDipOffsetMeters = eyeDipOffsetMeters;
            HeadbobAmplitudeMeters = headbobAmplitudeMeters;
        }
    }

    /// <summary>
    /// Pure C# camera kinetics solver computing dynamic FOV targets, strafe/slide roll,
    /// eye dip, and headbob amplitude with ADS attenuation and CameraMotionScale accessibility clamp.
    /// </summary>
    public sealed class CameraDynamicsDomain
    {
        public const float WalkFovOffsetDegrees = 0.0f;
        public const float CrouchFovOffsetDegrees = -2.0f;
        public const float SprintFovOffsetDegrees = 6.0f;
        public const float SlideFovOffsetDegrees = 9.0f;

        public const float MaxStrafeRollDegrees = 1.8f;
        public const float AdsStrafeRollMultiplier = 0.35f;
        public const float SlideRollDegrees = 2.8f;
        public const float SlideEyeDipMeters = -0.33f;

        public const float WalkHeadbobAmplitudeMeters = 0.018f;
        public const float SprintHeadbobAmplitudeMeters = 0.032f;
        public const float AdsHeadbobMultiplier = 0.20f;

        public const float MinFovDegrees = 40.0f;
        public const float MaxFovDegrees = 120.0f;

        public float CameraMotionScale { get; private set; } = 1.0f;

        public void SetCameraMotionScale(float scale01)
        {
            CameraMotionScale = ClampFinite(scale01, 0f, 1f, 1.0f);
        }

        public CameraDynamicsTarget Evaluate(
            float baseFovDegrees,
            float adsZoomMultiplier,
            float adsAmount01,
            bool isGrounded,
            bool isSprinting,
            bool isSliding,
            bool isCrouching,
            float lateralInput,
            float horizontalSpeedRatio01,
            float fovKickDegrees = 0f)
        {
            float safeBaseFov = ClampFinite(baseFovDegrees, 60f, 115f, 90f);
            float safeZoom = ClampFinite(adsZoomMultiplier, 0.50f, 0.95f, 0.78f);
            float safeAds = ClampFinite(adsAmount01, 0f, 1f, 0f);
            float safeLateral = ClampFinite(lateralInput, -1f, 1f, 0f);
            float safeSpeedRatio = ClampFinite(horizontalSpeedRatio01, 0f, 1.5f, 0f);
            float safeKick = ClampFinite(fovKickDegrees, -10f, 10f, 0f);

            float rawFovOffset;
            if (isSliding)
                rawFovOffset = SlideFovOffsetDegrees;
            else if (isSprinting)
                rawFovOffset = SprintFovOffsetDegrees;
            else if (isCrouching)
                rawFovOffset = CrouchFovOffsetDegrees;
            else
                rawFovOffset = WalkFovOffsetDegrees;

            float hipFov = safeBaseFov + rawFovOffset;
            float adsFov = safeBaseFov * safeZoom;
            float targetFov = hipFov + (adsFov - hipFov) * safeAds + safeKick;
            if (targetFov < MinFovDegrees) targetFov = MinFovDegrees;
            if (targetFov > MaxFovDegrees) targetFov = MaxFovDegrees;

            float adsRollAtten = 1f + (AdsStrafeRollMultiplier - 1f) * safeAds;
            float strafeRoll = -MaxStrafeRollDegrees * safeLateral * adsRollAtten * CameraMotionScale;
            float slideRoll = isSliding ? (SlideRollDegrees * adsRollAtten * CameraMotionScale) : 0f;
            float totalRoll = strafeRoll + slideRoll;

            float eyeDip = isSliding ? SlideEyeDipMeters : 0f;

            float baseBobAmp = 0f;
            if (isGrounded && !isSliding && safeSpeedRatio >= 0.08f)
            {
                baseBobAmp = isSprinting
                    ? SprintHeadbobAmplitudeMeters
                    : WalkHeadbobAmplitudeMeters * (safeSpeedRatio > 1f ? 1f : safeSpeedRatio);
            }

            float adsBobAtten = 1f + (AdsHeadbobMultiplier - 1f) * safeAds;
            float headbobAmp = baseBobAmp * adsBobAtten * CameraMotionScale;

            return new CameraDynamicsTarget(
                targetFovDegrees: targetFov,
                dynamicFovOffsetDegrees: rawFovOffset * (1f - safeAds),
                targetRollDegrees: totalRoll,
                strafeRollDegrees: strafeRoll,
                slideRollDegrees: slideRoll,
                eyeDipOffsetMeters: eyeDip,
                headbobAmplitudeMeters: headbobAmp);
        }

        private static float ClampFinite(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return fallback;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
