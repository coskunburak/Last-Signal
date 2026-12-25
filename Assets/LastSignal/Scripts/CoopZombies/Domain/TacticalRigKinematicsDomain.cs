using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Weapon grip archetype driving 3P High-Ready / ADS WeaponAimPivot offsets and Animator upper-body states.
    /// </summary>
    public enum WeaponGripStyle : byte
    {
        Pistol = 0,
        LongGun = 1
    }

    /// <summary>
    /// MultiAimConstraint weight distribution across Spine, Chest, and Head (sum == 1.00).
    /// </summary>
    public readonly struct TacticalRigAimWeights
    {
        public readonly float SpineWeight;
        public readonly float ChestWeight;
        public readonly float HeadWeight;

        public float TotalWeight => SpineWeight + ChestWeight + HeadWeight;

        public TacticalRigAimWeights(float spineWeight, float chestWeight, float headWeight)
        {
            SpineWeight = spineWeight;
            ChestWeight = chestWeight;
            HeadWeight = headWeight;
        }
    }

    /// <summary>
    /// Mutable state for smooth WeaponAimPivot offset interpolation and LeftHand_IK weight ramping.
    /// </summary>
    public struct TacticalRigKinematicsState
    {
        public Float3 CurrentPivotLocalOffset;
        public float LeftHandIkWeight;
        private bool _initialized;

        public bool IsInitialized => _initialized;

        public void Reset(WeaponGripStyle gripStyle = WeaponGripStyle.Pistol)
        {
            CurrentPivotLocalOffset = TacticalRigKinematicsDomain.GetHighReadyOffset(gripStyle);
            LeftHandIkWeight = 1f;
            _initialized = true;
        }

        internal void EnsureInitialized(WeaponGripStyle gripStyle)
        {
            if (!_initialized)
            {
                CurrentPivotLocalOffset = TacticalRigKinematicsDomain.GetHighReadyOffset(gripStyle);
                LeftHandIkWeight = 1f;
                _initialized = true;
            }
        }
    }

    /// <summary>
    /// Immutable kinematics output consumed by CoopTacticalAnimationRigDriver in LateUpdate with 0 B/frame GC.
    /// </summary>
    public readonly struct TacticalRigKinematicsResult
    {
        public readonly Float3 AimTargetWorldPos;
        public readonly Float3 WeaponPivotLocalOffset;
        public readonly float ClampedPitchDeg;
        public readonly float LeftHandIkWeight;
        public readonly WeaponGripStyle GripStyle;

        public TacticalRigKinematicsResult(
            Float3 aimTargetWorldPos,
            Float3 weaponPivotLocalOffset,
            float clampedPitchDeg,
            float leftHandIkWeight,
            WeaponGripStyle gripStyle)
        {
            AimTargetWorldPos = aimTargetWorldPos;
            WeaponPivotLocalOffset = weaponPivotLocalOffset;
            ClampedPitchDeg = clampedPitchDeg;
            LeftHandIkWeight = leftHandIkWeight;
            GripStyle = gripStyle;
        }

        public string ToDebugString()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "TacticalRig(style={0}, pitch={1:F1}, lhIk={2:F2}, pivot=({3:F3},{4:F3},{5:F3}))",
                GripStyle,
                ClampedPitchDeg,
                LeftHandIkWeight,
                WeaponPivotLocalOffset.X,
                WeaponPivotLocalOffset.Y,
                WeaponPivotLocalOffset.Z);
        }
    }

    /// <summary>
    /// Pure C# S-CHAR-07 kinematics solver:
    /// - AimTarget world position solver (clamped [-70°, +70°], 10m lookahead, zero NaN)
    /// - WeaponAimPivot smooth exponential interpolation (HighReady <-> ADS <-> Crouch, dt <= 0.05s)
    /// - LeftHandIkWeight linear ramp (1.0 -> 0.0 over 0.12s during Reloading, MeleeShoving, or Downed)
    /// - Deterministic Solo / NGO ownership resolver.
    /// </summary>
    public static class TacticalRigKinematicsDomain
    {
        public const float MaxDeltaTimeSeconds = 0.05f;
        public const float MinAimPitchDeg = -70.0f;
        public const float MaxAimPitchDeg = 70.0f;
        public const float AimLookaheadMeters = 10.0f;

        public const float SpineAimWeight = 0.18f;
        public const float ChestAimWeight = 0.30f;
        public const float HeadAimWeight = 0.30f;

        public const float PivotSmoothingRate = 14.0f;
        public const float LeftHandIkRampDurationSeconds = 0.12f;

        private const float DegToRad = MathF.PI / 180.0f;

        public static readonly TacticalRigAimWeights DefaultAimWeights =
            new TacticalRigAimWeights(SpineAimWeight, ChestAimWeight, HeadAimWeight);

        public static readonly Float3 PistolHighReadyOffset = new Float3(0.11f, 1.32f, 0.44f);
        public static readonly Float3 LongGunHighReadyOffset = new Float3(0.14f, 1.30f, 0.36f);

        public static readonly Float3 PistolAdsOffset = new Float3(0.02f, 1.44f, 0.40f);
        public static readonly Float3 LongGunAdsOffset = new Float3(0.04f, 1.44f, 0.32f);

        public static readonly Float3 CrouchPivotOffsetDelta = new Float3(0.0f, -0.42f, 0.03f);

        public static readonly Float3 StandingRightElbowHintLocal = new Float3(0.32f, 1.08f, 0.14f);
        public static readonly Float3 StandingLeftElbowHintLocal = new Float3(-0.30f, 1.08f, 0.20f);

        public static WeaponGripStyle ResolveWeaponGripStyle(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId))
                return WeaponGripStyle.LongGun;

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "wpn_compact_45", StringComparison.OrdinalIgnoreCase))
            {
                return WeaponGripStyle.Pistol;
            }

            return WeaponGripStyle.LongGun;
        }

        public static bool ResolveIsLocalOwner(bool isNetworkListening, bool isNetworkOwner)
        {
            return !isNetworkListening || isNetworkOwner;
        }

        public static float ClampPitchDeg(float pitchDeg)
        {
            if (!IsFinite(pitchDeg))
                return 0f;

            return ClampScalar(pitchDeg, MinAimPitchDeg, MaxAimPitchDeg);
        }

        public static Float3 GetHighReadyOffset(WeaponGripStyle gripStyle)
        {
            return gripStyle == WeaponGripStyle.Pistol
                ? PistolHighReadyOffset
                : LongGunHighReadyOffset;
        }

        public static Float3 GetAdsOffset(WeaponGripStyle gripStyle)
        {
            return gripStyle == WeaponGripStyle.Pistol
                ? PistolAdsOffset
                : LongGunAdsOffset;
        }

        public static Float3 ComputeAimTargetWorldPosition(
            Float3 shoulderPivotWorld,
            Float3 planarForwardUnit,
            float pitchDeg,
            float lookaheadMeters = AimLookaheadMeters)
        {
            Float3 safeOrigin = shoulderPivotWorld.Sanitized();

            Float3 fwd = planarForwardUnit.Sanitized();
            fwd.Y = 0f;
            float fwdSq = fwd.X * fwd.X + fwd.Z * fwd.Z;
            if (fwdSq > 0.000001f)
            {
                float invLen = 1.0f / MathF.Sqrt(fwdSq);
                fwd.X *= invLen;
                fwd.Z *= invLen;
            }
            else
            {
                fwd = new Float3(0f, 0f, 1f);
            }

            float safeLookahead = IsFinite(lookaheadMeters) && lookaheadMeters > 0.01f
                ? lookaheadMeters
                : AimLookaheadMeters;

            float pitchRad = ClampPitchDeg(pitchDeg) * DegToRad;
            float cosPitch = MathF.Cos(pitchRad);
            float sinPitch = MathF.Sin(pitchRad);

            var aimDir = new Float3(
                cosPitch * fwd.X,
                sinPitch,
                cosPitch * fwd.Z);

            return new Float3(
                safeOrigin.X + safeLookahead * aimDir.X,
                safeOrigin.Y + safeLookahead * aimDir.Y,
                safeOrigin.Z + safeLookahead * aimDir.Z);
        }

        public static Float3 ComputeTargetPivotLocalOffset(
            WeaponGripStyle gripStyle,
            float adsWeight01,
            float crouchWeight01)
        {
            float ads = IsFinite(adsWeight01) ? ClampScalar(adsWeight01, 0f, 1f) : 0f;
            float crouch = IsFinite(crouchWeight01) ? ClampScalar(crouchWeight01, 0f, 1f) : 0f;

            Float3 highReady = GetHighReadyOffset(gripStyle);
            Float3 adsOffset = GetAdsOffset(gripStyle);

            return new Float3(
                highReady.X + (adsOffset.X - highReady.X) * ads + CrouchPivotOffsetDelta.X * crouch,
                highReady.Y + (adsOffset.Y - highReady.Y) * ads + CrouchPivotOffsetDelta.Y * crouch,
                highReady.Z + (adsOffset.Z - highReady.Z) * ads + CrouchPivotOffsetDelta.Z * crouch);
        }

        public static Float3 StepWeaponPivotOffset(
            Float3 currentOffset,
            WeaponGripStyle gripStyle,
            float adsWeight01,
            float crouchWeight01,
            float dt)
        {
            Float3 safeCurrent = currentOffset.Sanitized();
            Float3 target = ComputeTargetPivotLocalOffset(gripStyle, adsWeight01, crouchWeight01);
            float clampedDt = ClampDeltaTime(dt);
            if (clampedDt <= 0f)
                return safeCurrent;

            float alpha = 1.0f - MathF.Exp(-PivotSmoothingRate * clampedDt);
            return new Float3(
                safeCurrent.X + (target.X - safeCurrent.X) * alpha,
                safeCurrent.Y + (target.Y - safeCurrent.Y) * alpha,
                safeCurrent.Z + (target.Z - safeCurrent.Z) * alpha);
        }

        public static float StepLeftHandIkWeight(
            float currentWeight,
            bool isReloading,
            bool isMeleeShoving,
            bool isDowned,
            float dt)
        {
            float safeCurrent = IsFinite(currentWeight) ? ClampScalar(currentWeight, 0f, 1f) : 1f;
            float target = (isReloading || isMeleeShoving || isDowned) ? 0f : 1f;
            float clampedDt = ClampDeltaTime(dt);
            if (clampedDt <= 0f)
                return safeCurrent;

            float maxStep = clampedDt / LeftHandIkRampDurationSeconds;
            if (safeCurrent < target)
                return ClampScalar(MathF.Min(target, safeCurrent + maxStep), 0f, 1f);
            if (safeCurrent > target)
                return ClampScalar(MathF.Max(target, safeCurrent - maxStep), 0f, 1f);

            return target;
        }

        public static TacticalRigKinematicsResult Step(
            ref TacticalRigKinematicsState state,
            Float3 shoulderPivotWorld,
            Float3 planarForwardUnit,
            float pitchDeg,
            WeaponGripStyle gripStyle,
            float adsWeight01,
            float crouchWeight01,
            bool isReloading,
            bool isMeleeShoving,
            bool isDowned,
            float dt)
        {
            state.EnsureInitialized(gripStyle);

            float clampedPitch = ClampPitchDeg(pitchDeg);
            Float3 aimTarget = ComputeAimTargetWorldPosition(
                shoulderPivotWorld,
                planarForwardUnit,
                clampedPitch,
                AimLookaheadMeters);

            state.CurrentPivotLocalOffset = StepWeaponPivotOffset(
                state.CurrentPivotLocalOffset,
                gripStyle,
                adsWeight01,
                crouchWeight01,
                dt);

            state.LeftHandIkWeight = StepLeftHandIkWeight(
                state.LeftHandIkWeight,
                isReloading,
                isMeleeShoving,
                isDowned,
                dt);

            return new TacticalRigKinematicsResult(
                aimTarget,
                state.CurrentPivotLocalOffset,
                clampedPitch,
                state.LeftHandIkWeight,
                gripStyle);
        }

        private static float ClampDeltaTime(float dt)
        {
            if (!IsFinite(dt) || dt <= 0f)
                return 0f;

            return dt > MaxDeltaTimeSeconds ? MaxDeltaTimeSeconds : dt;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float ClampScalar(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
