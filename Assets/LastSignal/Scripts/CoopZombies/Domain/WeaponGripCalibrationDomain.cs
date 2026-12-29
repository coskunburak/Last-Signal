using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Per-weapon grip archetype used by S-CHAR-09 1P & 3P calibration profiles.
    /// </summary>
    public enum WeaponGripClass : byte
    {
        Pistol = 0,
        Shotgun = 1,
        LongGun = 2,
        Melee = 3
    }

    /// <summary>
    /// Immutable per-weapon 1P & 3P grip, hip/ADS anchor, elbow hint, and slide-clearance profile.
    /// Pure C# (no UnityEngine dependencies).
    /// </summary>
    public readonly struct WeaponGripProfileData
    {
        public readonly string WeaponId;
        public readonly WeaponGripClass GripClass;
        public readonly Float3 FirstPersonHipAnchor;
        public readonly Float3 FirstPersonAdsAnchor;
        public readonly Float3 FirstPersonGripRLocal;
        public readonly Float3 FirstPersonGripLRelativeOffset;
        public readonly Float3 ThirdPersonGripRLocal;
        public readonly Float3 ThirdPersonGripLRelativeOffset;
        public readonly Float3 FirstPersonRightElbowHintLocal;
        public readonly Float3 FirstPersonLeftElbowHintLocal;
        public readonly Float3 ThirdPersonRightElbowHintLocal;
        public readonly Float3 ThirdPersonLeftElbowHintLocal;
        public readonly Float3 ThirdPersonHighReadyPivotOffset;
        public readonly Float3 ThirdPersonAdsPivotOffset;
        public readonly float MinSlideClearanceMeters;
        public readonly bool UsesLeftHandSupport;
        public readonly bool SupportsAds;

        public WeaponGripProfileData(
            string weaponId,
            WeaponGripClass gripClass,
            Float3 firstPersonHipAnchor,
            Float3 firstPersonAdsAnchor,
            Float3 firstPersonGripRLocal,
            Float3 firstPersonGripLRelativeOffset,
            Float3 thirdPersonGripRLocal,
            Float3 thirdPersonGripLRelativeOffset,
            Float3 firstPersonRightElbowHintLocal,
            Float3 firstPersonLeftElbowHintLocal,
            Float3 thirdPersonRightElbowHintLocal,
            Float3 thirdPersonLeftElbowHintLocal,
            Float3 thirdPersonHighReadyPivotOffset,
            Float3 thirdPersonAdsPivotOffset,
            float minSlideClearanceMeters,
            bool usesLeftHandSupport,
            bool supportsAds)
        {
            WeaponId = string.IsNullOrEmpty(weaponId) ? "wpn_m9_9mm" : weaponId;
            GripClass = gripClass;
            FirstPersonHipAnchor = firstPersonHipAnchor.Sanitized();
            FirstPersonAdsAnchor = firstPersonAdsAnchor.Sanitized();
            FirstPersonGripRLocal = firstPersonGripRLocal.Sanitized();
            FirstPersonGripLRelativeOffset = firstPersonGripLRelativeOffset.Sanitized();
            ThirdPersonGripRLocal = thirdPersonGripRLocal.Sanitized();
            ThirdPersonGripLRelativeOffset = thirdPersonGripLRelativeOffset.Sanitized();
            FirstPersonRightElbowHintLocal = firstPersonRightElbowHintLocal.Sanitized();
            FirstPersonLeftElbowHintLocal = firstPersonLeftElbowHintLocal.Sanitized();
            ThirdPersonRightElbowHintLocal = thirdPersonRightElbowHintLocal.Sanitized();
            ThirdPersonLeftElbowHintLocal = thirdPersonLeftElbowHintLocal.Sanitized();
            ThirdPersonHighReadyPivotOffset = thirdPersonHighReadyPivotOffset.Sanitized();
            ThirdPersonAdsPivotOffset = thirdPersonAdsPivotOffset.Sanitized();
            MinSlideClearanceMeters = WeaponGripCalibrationDomain.IsFiniteScalar(minSlideClearanceMeters) && minSlideClearanceMeters >= 0f
                ? minSlideClearanceMeters
                : WeaponGripCalibrationDomain.DefaultMinSlideClearanceMeters;
            UsesLeftHandSupport = usesLeftHandSupport;
            SupportsAds = supportsAds;
        }
    }

    /// <summary>
    /// Pure C# S-CHAR-09 weapon grip calibration solver:
    /// - Canonical 1P/3P profiles for M9 Tact-9mm, M870 Pump, wpn_arc_disruptor, and Crowbar
    /// - Slide/receiver clearance enforcement (y_gripR <= y_muzzle - 0.045m)
    /// - Smooth exponential Hip <-> ADS and Reload LeftHand_IK transitions (dt <= 0.05s, zero NaN).
    /// </summary>
    public static class WeaponGripCalibrationDomain
    {
        public const float MaxDeltaTimeSeconds = 0.05f;
        public const float DefaultMinSlideClearanceMeters = 0.045f;
        public const float DefaultLongGunLeftHandClearanceMeters = 0.040f;
        public const float AdsBlendRate = 14.0f;
        public const float LeftHandIkBlendRate = 16.0f;
        public const float ThirdPersonPivotSmoothingRate = 14.0f;

        public static readonly Float3 CanonicalFirstPersonRightElbowHint = new Float3(0.38f, -0.34f, 0.08f);
        public static readonly Float3 CanonicalFirstPersonLeftElbowHint = new Float3(-0.36f, -0.34f, 0.12f);

        public static readonly Float3 CanonicalThirdPersonRightElbowHint = new Float3(0.28f, 1.04f, 0.10f);
        public static readonly Float3 CanonicalThirdPersonLeftElbowHint = new Float3(-0.26f, 1.04f, 0.16f);

        public static readonly Float3 FirstPersonTuckedLeftHandLocal = new Float3(-0.32f, -0.42f, -0.05f);

        public static readonly WeaponGripProfileData M9Profile = new WeaponGripProfileData(
            weaponId: "wpn_m9_9mm",
            gripClass: WeaponGripClass.Pistol,
            firstPersonHipAnchor: new Float3(0.16f, -0.17f, 0.44f),
            firstPersonAdsAnchor: new Float3(0.00f, -0.095f, 0.34f),
            firstPersonGripRLocal: new Float3(0.022f, -0.068f, -0.118f),
            firstPersonGripLRelativeOffset: new Float3(-0.018f, -0.024f, 0.010f),
            thirdPersonGripRLocal: new Float3(0.014f, -0.056f, -0.082f),
            thirdPersonGripLRelativeOffset: new Float3(-0.016f, -0.016f, 0.012f),
            firstPersonRightElbowHintLocal: CanonicalFirstPersonRightElbowHint,
            firstPersonLeftElbowHintLocal: CanonicalFirstPersonLeftElbowHint,
            thirdPersonRightElbowHintLocal: new Float3(0.26f, 1.03f, 0.04f),
            thirdPersonLeftElbowHintLocal: new Float3(-0.24f, 1.02f, 0.10f),
            thirdPersonHighReadyPivotOffset: new Float3(0.095f, 1.275f, 0.350f),
            thirdPersonAdsPivotOffset: new Float3(0.030f, 1.385f, 0.365f),
            minSlideClearanceMeters: DefaultMinSlideClearanceMeters,
            usesLeftHandSupport: true,
            supportsAds: true);

        public static readonly WeaponGripProfileData M870Profile = new WeaponGripProfileData(
            weaponId: "wpn_m870_pump",
            gripClass: WeaponGripClass.Shotgun,
            firstPersonHipAnchor: new Float3(0.18f, -0.19f, 0.40f),
            firstPersonAdsAnchor: new Float3(0.00f, -0.105f, 0.30f),
            firstPersonGripRLocal: new Float3(0.026f, -0.058f, -0.305f),
            firstPersonGripLRelativeOffset: new Float3(-0.018f, -0.004f, 0.295f),
            thirdPersonGripRLocal: new Float3(0.014f, -0.048f, -0.195f),
            thirdPersonGripLRelativeOffset: new Float3(-0.014f, 0.006f, 0.165f),
            firstPersonRightElbowHintLocal: CanonicalFirstPersonRightElbowHint,
            firstPersonLeftElbowHintLocal: CanonicalFirstPersonLeftElbowHint,
            thirdPersonRightElbowHintLocal: new Float3(0.20f, 1.10f, -0.18f),
            thirdPersonLeftElbowHintLocal: new Float3(-0.18f, 1.00f, 0.15f),
            thirdPersonHighReadyPivotOffset: new Float3(0.125f, 1.275f, 0.245f),
            thirdPersonAdsPivotOffset: new Float3(0.070f, 1.365f, 0.230f),
            minSlideClearanceMeters: DefaultMinSlideClearanceMeters,
            usesLeftHandSupport: true,
            supportsAds: true);

        public static readonly WeaponGripProfileData ArcDisruptorProfile = new WeaponGripProfileData(
            weaponId: "wpn_arc_disruptor",
            gripClass: WeaponGripClass.LongGun,
            firstPersonHipAnchor: new Float3(0.19f, -0.20f, 0.42f),
            firstPersonAdsAnchor: new Float3(0.00f, -0.110f, 0.32f),
            firstPersonGripRLocal: new Float3(0.026f, -0.062f, -0.150f),
            firstPersonGripLRelativeOffset: new Float3(-0.018f, 0.004f, 0.270f),
            thirdPersonGripRLocal: new Float3(0.014f, -0.056f, -0.115f),
            thirdPersonGripLRelativeOffset: new Float3(-0.014f, 0.008f, 0.175f),
            firstPersonRightElbowHintLocal: CanonicalFirstPersonRightElbowHint,
            firstPersonLeftElbowHintLocal: CanonicalFirstPersonLeftElbowHint,
            thirdPersonRightElbowHintLocal: new Float3(0.20f, 1.10f, -0.18f),
            thirdPersonLeftElbowHintLocal: new Float3(-0.18f, 1.00f, 0.15f),
            thirdPersonHighReadyPivotOffset: new Float3(0.125f, 1.275f, 0.300f),
            thirdPersonAdsPivotOffset: new Float3(0.070f, 1.365f, 0.285f),
            minSlideClearanceMeters: DefaultMinSlideClearanceMeters,
            usesLeftHandSupport: true,
            supportsAds: true);

        public static readonly WeaponGripProfileData Compact45Profile = new WeaponGripProfileData(
            weaponId: "wpn_compact_45",
            gripClass: WeaponGripClass.LongGun,
            firstPersonHipAnchor: new Float3(0.18f, -0.19f, 0.41f),
            firstPersonAdsAnchor: new Float3(0.00f, -0.105f, 0.31f),
            firstPersonGripRLocal: new Float3(0.026f, -0.060f, -0.160f),
            firstPersonGripLRelativeOffset: new Float3(-0.018f, 0.002f, 0.275f),
            thirdPersonGripRLocal: new Float3(0.014f, -0.054f, -0.095f),
            thirdPersonGripLRelativeOffset: new Float3(-0.014f, 0.006f, 0.155f),
            firstPersonRightElbowHintLocal: CanonicalFirstPersonRightElbowHint,
            firstPersonLeftElbowHintLocal: CanonicalFirstPersonLeftElbowHint,
            thirdPersonRightElbowHintLocal: new Float3(0.20f, 1.10f, -0.18f),
            thirdPersonLeftElbowHintLocal: new Float3(-0.18f, 1.00f, 0.15f),
            thirdPersonHighReadyPivotOffset: new Float3(0.120f, 1.275f, 0.255f),
            thirdPersonAdsPivotOffset: new Float3(0.065f, 1.365f, 0.245f),
            minSlideClearanceMeters: DefaultMinSlideClearanceMeters,
            usesLeftHandSupport: true,
            supportsAds: true);

        public static readonly WeaponGripProfileData Mk14Profile = new WeaponGripProfileData(
            weaponId: "wpn_mk14_scout",
            gripClass: WeaponGripClass.LongGun,
            firstPersonHipAnchor: new Float3(0.18f, -0.19f, 0.41f),
            firstPersonAdsAnchor: new Float3(0.00f, -0.105f, 0.31f),
            firstPersonGripRLocal: new Float3(0.026f, -0.060f, -0.160f),
            firstPersonGripLRelativeOffset: new Float3(-0.018f, 0.002f, 0.275f),
            thirdPersonGripRLocal: new Float3(0.014f, -0.056f, -0.120f),
            thirdPersonGripLRelativeOffset: new Float3(-0.014f, 0.008f, 0.175f),
            firstPersonRightElbowHintLocal: CanonicalFirstPersonRightElbowHint,
            firstPersonLeftElbowHintLocal: CanonicalFirstPersonLeftElbowHint,
            thirdPersonRightElbowHintLocal: new Float3(0.20f, 1.10f, -0.18f),
            thirdPersonLeftElbowHintLocal: new Float3(-0.18f, 1.00f, 0.15f),
            thirdPersonHighReadyPivotOffset: new Float3(0.125f, 1.275f, 0.310f),
            thirdPersonAdsPivotOffset: new Float3(0.070f, 1.365f, 0.295f),
            minSlideClearanceMeters: DefaultMinSlideClearanceMeters,
            usesLeftHandSupport: true,
            supportsAds: true);

        public static readonly WeaponGripProfileData CrowbarProfile = new WeaponGripProfileData(
            weaponId: "wpn_crowbar_melee",
            gripClass: WeaponGripClass.Melee,
            firstPersonHipAnchor: new Float3(0.22f, -0.22f, 0.46f),
            firstPersonAdsAnchor: new Float3(0.22f, -0.22f, 0.46f),
            firstPersonGripRLocal: new Float3(0.024f, -0.035f, -0.010f),
            firstPersonGripLRelativeOffset: new Float3(-0.180f, -0.180f, -0.100f),
            thirdPersonGripRLocal: new Float3(0.020f, -0.030f, -0.010f),
            thirdPersonGripLRelativeOffset: new Float3(-0.180f, -0.180f, -0.100f),
            firstPersonRightElbowHintLocal: CanonicalFirstPersonRightElbowHint,
            firstPersonLeftElbowHintLocal: CanonicalFirstPersonLeftElbowHint,
            thirdPersonRightElbowHintLocal: new Float3(0.28f, 1.04f, -0.02f),
            thirdPersonLeftElbowHintLocal: new Float3(-0.24f, 1.02f, 0.08f),
            thirdPersonHighReadyPivotOffset: new Float3(0.165f, 1.220f, 0.265f),
            thirdPersonAdsPivotOffset: new Float3(0.165f, 1.220f, 0.265f),
            minSlideClearanceMeters: DefaultMinSlideClearanceMeters,
            usesLeftHandSupport: false,
            supportsAds: false);

        public static readonly WeaponGripProfileData DefaultLongGunFallbackProfile = new WeaponGripProfileData(
            weaponId: "default_longgun",
            gripClass: WeaponGripClass.LongGun,
            firstPersonHipAnchor: new Float3(0.18f, -0.19f, 0.41f),
            firstPersonAdsAnchor: new Float3(0.00f, -0.105f, 0.31f),
            firstPersonGripRLocal: new Float3(0.026f, -0.060f, -0.160f),
            firstPersonGripLRelativeOffset: new Float3(-0.018f, 0.002f, 0.275f),
            thirdPersonGripRLocal: new Float3(0.014f, -0.056f, -0.112f),
            thirdPersonGripLRelativeOffset: new Float3(-0.014f, 0.008f, 0.175f),
            firstPersonRightElbowHintLocal: CanonicalFirstPersonRightElbowHint,
            firstPersonLeftElbowHintLocal: CanonicalFirstPersonLeftElbowHint,
            thirdPersonRightElbowHintLocal: new Float3(0.20f, 1.10f, -0.18f),
            thirdPersonLeftElbowHintLocal: new Float3(-0.18f, 1.00f, 0.15f),
            thirdPersonHighReadyPivotOffset: new Float3(0.125f, 1.275f, 0.300f),
            thirdPersonAdsPivotOffset: new Float3(0.070f, 1.365f, 0.285f),
            minSlideClearanceMeters: DefaultMinSlideClearanceMeters,
            usesLeftHandSupport: true,
            supportsAds: true);

        public static string NormalizeWeaponId(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
                return "wpn_m9_9mm";

            string trimmed = weaponId.Trim().ToLowerInvariant();
            if (trimmed == "m9" || trimmed == "m9_tact_9mm" || trimmed == "wpn_m9_9mm" || trimmed.Contains("m9_9mm"))
                return "wpn_m9_9mm";
            if (trimmed == "m870" || trimmed == "m870_pump" || trimmed == "wpn_m870_pump" || trimmed.Contains("m870"))
                return "wpn_m870_pump";
            if (trimmed == "arc" || trimmed == "arc_disruptor" || trimmed == "wpn_arc_disruptor" || trimmed.Contains("disruptor"))
                return "wpn_arc_disruptor";
            if (trimmed == "crowbar" || trimmed == "melee" || trimmed == "wpn_crowbar_melee" || trimmed.Contains("crowbar"))
                return "wpn_crowbar_melee";

            return trimmed;
        }

        public static WeaponGripClass ResolveWeaponGripClass(string weaponId)
        {
            string normalized = NormalizeWeaponId(weaponId);
            switch (normalized)
            {
                case "wpn_m9_9mm":
                case "wpn_357_revolver":
                    return WeaponGripClass.Pistol;
                case "wpn_compact_45":
                    return WeaponGripClass.LongGun;
                case "wpn_m870_pump":
                    return WeaponGripClass.Shotgun;
                case "wpn_crowbar_melee":
                    return WeaponGripClass.Melee;
                default:
                    if (normalized.Contains("shotgun"))
                        return WeaponGripClass.Shotgun;
                    if (normalized.Contains("pistol") || normalized.Contains("revolver"))
                        return WeaponGripClass.Pistol;
                    if (normalized.Contains("crowbar") || normalized.Contains("melee"))
                        return WeaponGripClass.Melee;
                    return WeaponGripClass.LongGun;
            }
        }

        public static WeaponGripProfileData GetDefaultProfile(string weaponId)
        {
            string normalized = NormalizeWeaponId(weaponId);
            switch (normalized)
            {
                case "wpn_m9_9mm":
                    return M9Profile;
                case "wpn_m870_pump":
                    return M870Profile;
                case "wpn_arc_disruptor":
                    return ArcDisruptorProfile;
                case "wpn_compact_45":
                    return Compact45Profile;
                case "wpn_mk14_scout":
                    return Mk14Profile;
                case "wpn_crowbar_melee":
                    return CrowbarProfile;
                case "wpn_357_revolver":
                    return new WeaponGripProfileData(
                        normalized,
                        WeaponGripClass.Pistol,
                        M9Profile.FirstPersonHipAnchor,
                        M9Profile.FirstPersonAdsAnchor,
                        M9Profile.FirstPersonGripRLocal,
                        M9Profile.FirstPersonGripLRelativeOffset,
                        M9Profile.ThirdPersonGripRLocal,
                        M9Profile.ThirdPersonGripLRelativeOffset,
                        M9Profile.FirstPersonRightElbowHintLocal,
                        M9Profile.FirstPersonLeftElbowHintLocal,
                        M9Profile.ThirdPersonRightElbowHintLocal,
                        M9Profile.ThirdPersonLeftElbowHintLocal,
                        M9Profile.ThirdPersonHighReadyPivotOffset,
                        M9Profile.ThirdPersonAdsPivotOffset,
                        M9Profile.MinSlideClearanceMeters,
                        usesLeftHandSupport: true,
                        supportsAds: true);
                default:
                    return new WeaponGripProfileData(
                        normalized,
                        ResolveWeaponGripClass(normalized),
                        DefaultLongGunFallbackProfile.FirstPersonHipAnchor,
                        DefaultLongGunFallbackProfile.FirstPersonAdsAnchor,
                        DefaultLongGunFallbackProfile.FirstPersonGripRLocal,
                        DefaultLongGunFallbackProfile.FirstPersonGripLRelativeOffset,
                        DefaultLongGunFallbackProfile.ThirdPersonGripRLocal,
                        DefaultLongGunFallbackProfile.ThirdPersonGripLRelativeOffset,
                        DefaultLongGunFallbackProfile.FirstPersonRightElbowHintLocal,
                        DefaultLongGunFallbackProfile.FirstPersonLeftElbowHintLocal,
                        DefaultLongGunFallbackProfile.ThirdPersonRightElbowHintLocal,
                        DefaultLongGunFallbackProfile.ThirdPersonLeftElbowHintLocal,
                        DefaultLongGunFallbackProfile.ThirdPersonHighReadyPivotOffset,
                        DefaultLongGunFallbackProfile.ThirdPersonAdsPivotOffset,
                        DefaultLongGunFallbackProfile.MinSlideClearanceMeters,
                        usesLeftHandSupport: true,
                        supportsAds: true);
            }
        }

        public static bool IsHandBelowSlideClearance(
            float handLocalY,
            float muzzleLocalY,
            float minClearanceMeters = DefaultMinSlideClearanceMeters)
        {
            if (!IsFiniteScalar(handLocalY) || !IsFiniteScalar(muzzleLocalY) || !IsFiniteScalar(minClearanceMeters))
                return false;

            float safeClearance = minClearanceMeters > 0f ? minClearanceMeters : 0f;
            return handLocalY <= (muzzleLocalY - safeClearance) + 0.0001f;
        }

        public static Float3 ClampGripBelowSlideClearance(
            Float3 gripLocal,
            float muzzleLocalY,
            float minClearanceMeters = DefaultMinSlideClearanceMeters)
        {
            Float3 sanitized = gripLocal.Sanitized();
            if (!IsFiniteScalar(muzzleLocalY))
                return sanitized;

            float safeClearance = IsFiniteScalar(minClearanceMeters) && minClearanceMeters >= 0f
                ? minClearanceMeters
                : DefaultMinSlideClearanceMeters;
            float maxY = muzzleLocalY - safeClearance;
            if (sanitized.Y > maxY)
                sanitized.Y = maxY;

            return sanitized;
        }

        public static void ComputeClearedGripPositions(
            in WeaponGripProfileData profile,
            float muzzleLocalY,
            bool isThirdPerson,
            out Float3 gripRLocal,
            out Float3 gripLLocal)
        {
            Float3 rawGripR = isThirdPerson ? profile.ThirdPersonGripRLocal : profile.FirstPersonGripRLocal;
            Float3 relOffsetL = isThirdPerson ? profile.ThirdPersonGripLRelativeOffset : profile.FirstPersonGripLRelativeOffset;

            if (profile.GripClass == WeaponGripClass.Melee)
            {
                gripRLocal = rawGripR.Sanitized();
                gripLLocal = (gripRLocal + relOffsetL).Sanitized();
                return;
            }

            float rightClearance = profile.MinSlideClearanceMeters > 0f
                ? profile.MinSlideClearanceMeters
                : DefaultMinSlideClearanceMeters;
            gripRLocal = ClampGripBelowSlideClearance(rawGripR, muzzleLocalY, rightClearance);

            float leftClearance = profile.GripClass == WeaponGripClass.Pistol
                ? rightClearance
                : DefaultLongGunLeftHandClearanceMeters;
            gripLLocal = ClampGripBelowSlideClearance(gripRLocal + relOffsetL, muzzleLocalY, leftClearance);
        }

        public static float StepExponentialBlend(float current01, float target01, float ratePerSecond, float dt)
        {
            float safeCurrent = Clamp01(current01);
            float safeTarget = Clamp01(target01);
            float clampedDt = SanitizeDeltaTime(dt);
            if (clampedDt <= 0f)
                return safeCurrent;

            float safeRate = IsFiniteScalar(ratePerSecond) && ratePerSecond > 0f ? ratePerSecond : AdsBlendRate;
            float alpha = 1.0f - MathF.Exp(-safeRate * clampedDt);
            return Clamp01(safeCurrent + (safeTarget - safeCurrent) * alpha);
        }

        public static Float3 InterpolateFirstPersonAnchor(in WeaponGripProfileData profile, float adsBlend01)
        {
            if (!profile.SupportsAds)
                return profile.FirstPersonHipAnchor.Sanitized();

            float t = Clamp01(adsBlend01);
            Float3 hip = profile.FirstPersonHipAnchor.Sanitized();
            Float3 ads = profile.FirstPersonAdsAnchor.Sanitized();
            return hip + (ads - hip) * t;
        }

        public static float ResolveReloadLeftHandIkTargetWeight(
            FirstPersonReloadStage reloadStage,
            bool isReloading,
            bool isShoving,
            bool usesLeftHandSupport)
        {
            if (!usesLeftHandSupport || isShoving)
                return 0f;

            if (!isReloading || reloadStage == FirstPersonReloadStage.Ready || reloadStage == FirstPersonReloadStage.Chambered)
                return 1f;

            switch (reloadStage)
            {
                case FirstPersonReloadStage.ReserveLocked:
                    return 0.45f;
                case FirstPersonReloadStage.MagOut:
                case FirstPersonReloadStage.MagIn:
                    return 0f;
                default:
                    return 1f;
            }
        }

        public static float StepLeftHandIkWeight(
            float currentWeight,
            FirstPersonReloadStage reloadStage,
            bool isReloading,
            bool isShoving,
            bool usesLeftHandSupport,
            float dt)
        {
            if (!usesLeftHandSupport)
                return 0f;

            float target = ResolveReloadLeftHandIkTargetWeight(reloadStage, isReloading, isShoving, usesLeftHandSupport: true);
            return StepExponentialBlend(currentWeight, target, LeftHandIkBlendRate, dt);
        }

        public static Float3 StepThirdPersonPivotOffset(
            Float3 currentOffset,
            in WeaponGripProfileData profile,
            float adsWeight01,
            float crouchWeight01,
            float dt)
        {
            Float3 safeCurrent = currentOffset.Sanitized();
            float ads = profile.SupportsAds ? Clamp01(adsWeight01) : 0f;
            float crouch = Clamp01(crouchWeight01);

            Float3 highReady = profile.ThirdPersonHighReadyPivotOffset.Sanitized();
            Float3 adsPivot = profile.ThirdPersonAdsPivotOffset.Sanitized();
            Float3 crouchDelta = TacticalRigKinematicsDomain.CrouchPivotOffsetDelta;

            Float3 target = new Float3(
                highReady.X + (adsPivot.X - highReady.X) * ads + crouchDelta.X * crouch,
                highReady.Y + (adsPivot.Y - highReady.Y) * ads + crouchDelta.Y * crouch,
                highReady.Z + (adsPivot.Z - highReady.Z) * ads + crouchDelta.Z * crouch);

            float clampedDt = SanitizeDeltaTime(dt);
            if (clampedDt <= 0f)
                return safeCurrent;

            float alpha = 1.0f - MathF.Exp(-ThirdPersonPivotSmoothingRate * clampedDt);
            return new Float3(
                safeCurrent.X + (target.X - safeCurrent.X) * alpha,
                safeCurrent.Y + (target.Y - safeCurrent.Y) * alpha,
                safeCurrent.Z + (target.Z - safeCurrent.Z) * alpha);
        }

        public static float SanitizeDeltaTime(float dt)
        {
            if (!IsFiniteScalar(dt) || dt <= 0f)
                return 0f;
            return dt > MaxDeltaTimeSeconds ? MaxDeltaTimeSeconds : dt;
        }

        public static float Clamp01(float value)
        {
            if (!IsFiniteScalar(value))
                return 0f;
            if (value <= 0f)
                return 0f;
            if (value >= 1f)
                return 1f;
            return value;
        }

        public static bool IsFiniteScalar(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
