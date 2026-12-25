using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// First-person viewmodel reload phase mapped cleanly to <see cref="MechanicalReloadStage"/>.
    /// </summary>
    public enum FirstPersonReloadStage
    {
        Ready = 0,
        ReserveLocked = 1,
        MagOut = 2,
        MagIn = 3,
        Chambered = 4
    }

    public readonly struct FirstPersonWeaponAnchorProfile
    {
        public readonly Float3 HipLocalPosition;
        public readonly Float3 HipLocalEuler;
        public readonly Float3 AdsLocalPosition;
        public readonly Float3 AdsLocalEuler;
        public readonly Float3 ShoulderRigLocalOffset;
        public readonly float LeftHandHipWeight;
        public readonly float LeftHandAdsWeight;
        public readonly bool SupportsTwoHandSupportGrip;

        public FirstPersonWeaponAnchorProfile(
            Float3 hipLocalPosition,
            Float3 hipLocalEuler,
            Float3 adsLocalPosition,
            Float3 adsLocalEuler,
            Float3 shoulderRigLocalOffset,
            float leftHandHipWeight,
            float leftHandAdsWeight,
            bool supportsTwoHandSupportGrip)
        {
            HipLocalPosition = hipLocalPosition;
            HipLocalEuler = hipLocalEuler;
            AdsLocalPosition = adsLocalPosition;
            AdsLocalEuler = adsLocalEuler;
            ShoulderRigLocalOffset = shoulderRigLocalOffset;
            LeftHandHipWeight = leftHandHipWeight;
            LeftHandAdsWeight = leftHandAdsWeight;
            SupportsTwoHandSupportGrip = supportsTwoHandSupportGrip;
        }
    }

    public readonly struct FirstPersonRigStepInput
    {
        public readonly float DeltaTime;
        public readonly float AdsFactor;
        public readonly FirstPersonReloadStage ReloadStage;
        public readonly bool IsReloading;
        public readonly bool IsShoving;
        public readonly bool IsTwoHandEquipped;

        public FirstPersonRigStepInput(
            float deltaTime,
            float adsFactor,
            FirstPersonReloadStage reloadStage,
            bool isReloading,
            bool isShoving,
            bool isTwoHandEquipped)
        {
            DeltaTime = deltaTime;
            AdsFactor = adsFactor;
            ReloadStage = reloadStage;
            IsReloading = isReloading;
            IsShoving = isShoving;
            IsTwoHandEquipped = isTwoHandEquipped;
        }
    }

    public struct FirstPersonRigState
    {
        public float CurrentRightHandIkWeight;
        public float CurrentLeftHandIkWeight;
        public float CurrentReloadRollDeg;
        public float CurrentAdsBlend;

        public static FirstPersonRigState CreateInitial()
        {
            return new FirstPersonRigState
            {
                CurrentRightHandIkWeight = 1f,
                CurrentLeftHandIkWeight = 1f,
                CurrentReloadRollDeg = 0f,
                CurrentAdsBlend = 0f
            };
        }
    }

    /// <summary>
    /// Pure C# domain solver for first-person Synty arm viewmodel anchors, elbow frustum-safe hints,
    /// ADS smoothing, and 5-stage active reload left-hand IK detachment/re-seat timing.
    /// Zero UnityEngine dependencies.
    /// </summary>
    public static class FirstPersonViewModelRigDomain
    {
        public const float MaxSafeDeltaTime = 0.05f;
        public const float LeftHandBlendSpeed = 14f;
        public const float RightHandBlendSpeed = 18f;
        public const float ReloadRollSpeed = 12f;
        public const float AdsBlendSpeed = 14f;

        /// <summary>
        /// Synty 1P arm root sits below and slightly behind the camera eye so shoulders stay off-screen
        /// while elbows and forearms frame the weapon naturally in FP view.
        /// </summary>
        public static readonly Float3 DefaultShoulderRigLocalOffset = new Float3(0.0f, -0.18f, -0.06f);

        /// <summary>
        /// First-person frustum-safe elbow hint positions in FP_UnifiedMotionPivot local space (+Z forward, +Y up):
        /// kept low and tucked outward/behind the camera frustum so forearms frame the weapon naturally.
        /// </summary>
        public static readonly Float3 FirstPersonRightElbowHintLocal = new Float3(0.28f, -0.24f, 0.04f);
        public static readonly Float3 FirstPersonLeftElbowHintLocal = new Float3(-0.26f, -0.24f, 0.08f);

        public static readonly FirstPersonWeaponAnchorProfile PistolAnchorProfile = new FirstPersonWeaponAnchorProfile(
            hipLocalPosition: new Float3(0.16f, -0.15f, 0.34f),
            hipLocalEuler: new Float3(0f, 0f, 0f),
            adsLocalPosition: new Float3(0.0f, -0.068f, 0.28f),
            adsLocalEuler: new Float3(0f, 0f, 0f),
            shoulderRigLocalOffset: DefaultShoulderRigLocalOffset,
            leftHandHipWeight: 1f,
            leftHandAdsWeight: 1f,
            supportsTwoHandSupportGrip: true);

        public static readonly FirstPersonWeaponAnchorProfile ShotgunAnchorProfile = new FirstPersonWeaponAnchorProfile(
            hipLocalPosition: new Float3(0.17f, -0.17f, 0.32f),
            hipLocalEuler: new Float3(0f, 0f, 0f),
            adsLocalPosition: new Float3(0.0f, -0.072f, 0.25f),
            adsLocalEuler: new Float3(0f, 0f, 0f),
            shoulderRigLocalOffset: DefaultShoulderRigLocalOffset,
            leftHandHipWeight: 1f,
            leftHandAdsWeight: 1f,
            supportsTwoHandSupportGrip: true);

        public static readonly FirstPersonWeaponAnchorProfile ArcDisruptorAnchorProfile = new FirstPersonWeaponAnchorProfile(
            hipLocalPosition: new Float3(0.16f, -0.16f, 0.30f),
            hipLocalEuler: new Float3(0f, 0f, 0f),
            adsLocalPosition: new Float3(0.0f, -0.070f, 0.24f),
            adsLocalEuler: new Float3(0f, 0f, 0f),
            shoulderRigLocalOffset: DefaultShoulderRigLocalOffset,
            leftHandHipWeight: 1f,
            leftHandAdsWeight: 1f,
            supportsTwoHandSupportGrip: true);

        public static FirstPersonWeaponAnchorProfile GetAnchorsForWeapon(string weaponId)
        {
            if (string.IsNullOrWhiteSpace(weaponId))
                return PistolAnchorProfile;

            string normalized = weaponId.Trim().ToLowerInvariant();
            if (normalized.Contains("disruptor") || normalized.Contains("arc"))
                return ArcDisruptorAnchorProfile;

            if (normalized.Contains("m870") || normalized.Contains("shotgun"))
                return ShotgunAnchorProfile;

            return PistolAnchorProfile;
        }

        public static bool IsFiniteScalar(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        public static float SanitizeDeltaTime(float dt)
        {
            if (!IsFiniteScalar(dt) || dt <= 0f)
                return 0f;
            return dt > MaxSafeDeltaTime ? MaxSafeDeltaTime : dt;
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

        public static float ResolveTargetLeftHandIkWeight(
            FirstPersonReloadStage reloadStage,
            bool isReloading,
            bool isShoving,
            bool isTwoHandEquipped)
        {
            if (!isTwoHandEquipped)
                return 0f;

            if (isShoving)
                return 0.65f;

            if (!isReloading && reloadStage == FirstPersonReloadStage.Ready)
                return 1f;

            switch (reloadStage)
            {
                case FirstPersonReloadStage.Ready:
                    return 1f;
                case FirstPersonReloadStage.ReserveLocked:
                    return 0.65f;
                case FirstPersonReloadStage.MagOut:
                    return 0.15f;
                case FirstPersonReloadStage.MagIn:
                    return 0.90f;
                case FirstPersonReloadStage.Chambered:
                    return 1f;
                default:
                    return 1f;
            }
        }

        public static float ResolveTargetReloadRollDeg(FirstPersonReloadStage reloadStage, bool isReloading)
        {
            if (!isReloading && reloadStage == FirstPersonReloadStage.Ready)
                return 0f;

            switch (reloadStage)
            {
                case FirstPersonReloadStage.ReserveLocked:
                    return 12f;
                case FirstPersonReloadStage.MagOut:
                    return 22f;
                case FirstPersonReloadStage.MagIn:
                    return 10f;
                case FirstPersonReloadStage.Chambered:
                    return 4f;
                case FirstPersonReloadStage.Ready:
                default:
                    return 0f;
            }
        }

        public static Float3 InterpolateWeaponAnchorPosition(in FirstPersonWeaponAnchorProfile profile, float adsBlend)
        {
            float t = Clamp01(adsBlend);
            return profile.HipLocalPosition + (profile.AdsLocalPosition - profile.HipLocalPosition) * t;
        }

        public static FirstPersonRigState Step(in FirstPersonRigState current, in FirstPersonRigStepInput input)
        {
            float dt = SanitizeDeltaTime(input.DeltaTime);

            FirstPersonRigState next = new FirstPersonRigState
            {
                CurrentRightHandIkWeight = IsFiniteScalar(current.CurrentRightHandIkWeight)
                    ? Clamp01(current.CurrentRightHandIkWeight)
                    : 1f,
                CurrentLeftHandIkWeight = IsFiniteScalar(current.CurrentLeftHandIkWeight)
                    ? Clamp01(current.CurrentLeftHandIkWeight)
                    : 1f,
                CurrentReloadRollDeg = IsFiniteScalar(current.CurrentReloadRollDeg)
                    ? current.CurrentReloadRollDeg
                    : 0f,
                CurrentAdsBlend = IsFiniteScalar(current.CurrentAdsBlend)
                    ? Clamp01(current.CurrentAdsBlend)
                    : 0f
            };

            float targetAds = Clamp01(input.AdsFactor);
            float targetRightWeight = 1f;
            float targetLeftWeight = ResolveTargetLeftHandIkWeight(
                input.ReloadStage,
                input.IsReloading,
                input.IsShoving,
                input.IsTwoHandEquipped);
            float targetRoll = ResolveTargetReloadRollDeg(input.ReloadStage, input.IsReloading);

            if (dt <= 0f)
                return next;

            float rightAlpha = 1f - (float)Math.Exp(-RightHandBlendSpeed * dt);
            float leftAlpha = 1f - (float)Math.Exp(-LeftHandBlendSpeed * dt);
            float rollAlpha = 1f - (float)Math.Exp(-ReloadRollSpeed * dt);
            float adsAlpha = 1f - (float)Math.Exp(-AdsBlendSpeed * dt);

            next.CurrentRightHandIkWeight = Clamp01(next.CurrentRightHandIkWeight + (targetRightWeight - next.CurrentRightHandIkWeight) * rightAlpha);
            next.CurrentLeftHandIkWeight = Clamp01(next.CurrentLeftHandIkWeight + (targetLeftWeight - next.CurrentLeftHandIkWeight) * leftAlpha);
            next.CurrentReloadRollDeg = next.CurrentReloadRollDeg + (targetRoll - next.CurrentReloadRollDeg) * rollAlpha;
            next.CurrentAdsBlend = Clamp01(next.CurrentAdsBlend + (targetAds - next.CurrentAdsBlend) * adsAlpha);

            return next;
        }
    }
}
