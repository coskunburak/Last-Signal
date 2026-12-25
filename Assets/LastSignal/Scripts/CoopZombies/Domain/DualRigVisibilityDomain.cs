using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Viewer presentation state driving the Dual-Rig visibility, layer, shadow, and flashlight Truth Matrix.
    /// </summary>
    public enum DualRigPresentationMode : byte
    {
        LocalFirstPerson = 0,
        LocalThirdPersonDebug = 1,
        RemoteThirdPerson = 2,
        DeadOrSpectating = 3
    }

    /// <summary>
    /// Engine-independent shadow casting policy mapped to UnityEngine.Rendering.ShadowCastingMode at runtime.
    /// </summary>
    public enum RigShadowPolicy : byte
    {
        Off = 0,
        On = 1,
        ShadowsOnly = 2
    }

    /// <summary>
    /// Active single-source flashlight anchor socket.
    /// </summary>
    public enum FlashlightSocketSource : byte
    {
        None = 0,
        FirstPersonMuzzle = 1,
        ThirdPersonWeaponMuzzle = 2
    }

    /// <summary>
    /// Atomic Dual-Rig presentation plan resolved from player ownership, debug toggle, death/spectate, and flashlight state.
    /// </summary>
    public readonly struct DualRigVisibilityPlan
    {
        public readonly bool FpRigActive;
        public readonly RigShadowPolicy FpShadowPolicy;
        public readonly bool TpRigActive;
        public readonly bool TpUseLocalHiddenLayer; // true => TP_LocalBody, false => Default
        public readonly RigShadowPolicy TpShadowPolicy;
        public readonly FlashlightSocketSource ActiveFlashlightSource;
        public readonly bool FpConeMeshActive;
        public readonly bool TpConeMeshActive;

        public DualRigVisibilityPlan(
            bool fpRigActive,
            RigShadowPolicy fpShadowPolicy,
            bool tpRigActive,
            bool tpUseLocalHiddenLayer,
            RigShadowPolicy tpShadowPolicy,
            FlashlightSocketSource activeFlashlightSource,
            bool fpConeMeshActive,
            bool tpConeMeshActive)
        {
            FpRigActive = fpRigActive;
            FpShadowPolicy = fpShadowPolicy;
            TpRigActive = tpRigActive;
            TpUseLocalHiddenLayer = tpUseLocalHiddenLayer;
            TpShadowPolicy = tpShadowPolicy;
            ActiveFlashlightSource = activeFlashlightSource;
            FpConeMeshActive = fpConeMeshActive;
            TpConeMeshActive = tpConeMeshActive;
        }
    }

    /// <summary>
    /// Calibrated 3P upper-body pitch distribution and high-ready tactical shoulder-pocket IK configuration
    /// for the Synty POLYGON Starter Pack Humanoid rig.
    /// </summary>
    public readonly struct TacticalAimPoseConfig
    {
        public static readonly TacticalAimPoseConfig DefaultSyntyStarter = new TacticalAimPoseConfig(
            spinePitchWeight: 0.30f,
            chestPitchWeight: 0.40f,
            headPitchWeight: 0.30f,
            maxAimPitchDeg: 75.0f,
            standingShoulderHeight: 1.42f,
            crouchShoulderHeight: 0.98f,
            aimForwardReachMeters: 0.46f,
            aimRightShoulderOffset: 0.14f);

        public readonly float SpinePitchWeight;
        public readonly float ChestPitchWeight;
        public readonly float HeadPitchWeight;
        public readonly float MaxAimPitchDeg;
        public readonly float StandingShoulderHeight;
        public readonly float CrouchShoulderHeight;
        public readonly float AimForwardReachMeters;
        public readonly float AimRightShoulderOffset;

        public TacticalAimPoseConfig(
            float spinePitchWeight,
            float chestPitchWeight,
            float headPitchWeight,
            float maxAimPitchDeg,
            float standingShoulderHeight,
            float crouchShoulderHeight,
            float aimForwardReachMeters,
            float aimRightShoulderOffset)
        {
            SpinePitchWeight = spinePitchWeight;
            ChestPitchWeight = chestPitchWeight;
            HeadPitchWeight = headPitchWeight;
            MaxAimPitchDeg = maxAimPitchDeg;
            StandingShoulderHeight = standingShoulderHeight;
            CrouchShoulderHeight = crouchShoulderHeight;
            AimForwardReachMeters = aimForwardReachMeters;
            AimRightShoulderOffset = aimRightShoulderOffset;
        }
    }

    /// <summary>
    /// Pure C# Dual-Rig visibility Truth Matrix resolver and 3P tactical aim kinematics solver.
    /// </summary>
    public static class DualRigVisibilityDomain
    {
        public const float LocalShadowBackOffsetMeters = -0.10f;
        private const float DegToRad = MathF.PI / 180f;

        public static DualRigPresentationMode ResolvePresentationMode(
            bool isLocalOwner,
            bool isThirdPersonDebugActive,
            bool isDeadOrSpectating)
        {
            if (isDeadOrSpectating)
                return DualRigPresentationMode.DeadOrSpectating;

            if (!isLocalOwner)
                return DualRigPresentationMode.RemoteThirdPerson;

            return isThirdPersonDebugActive
                ? DualRigPresentationMode.LocalThirdPersonDebug
                : DualRigPresentationMode.LocalFirstPerson;
        }

        public static DualRigVisibilityPlan Resolve(
            bool isLocalOwner,
            bool isThirdPersonDebugActive,
            bool isDeadOrSpectating,
            bool isFlashlightEnabled)
        {
            DualRigPresentationMode mode = ResolvePresentationMode(
                isLocalOwner,
                isThirdPersonDebugActive,
                isDeadOrSpectating);

            switch (mode)
            {
                case DualRigPresentationMode.DeadOrSpectating:
                    return new DualRigVisibilityPlan(
                        fpRigActive: false,
                        fpShadowPolicy: RigShadowPolicy.Off,
                        tpRigActive: true,
                        tpUseLocalHiddenLayer: false,
                        tpShadowPolicy: RigShadowPolicy.On,
                        activeFlashlightSource: FlashlightSocketSource.None,
                        fpConeMeshActive: false,
                        tpConeMeshActive: false);

                case DualRigPresentationMode.RemoteThirdPerson:
                case DualRigPresentationMode.LocalThirdPersonDebug:
                    return new DualRigVisibilityPlan(
                        fpRigActive: false,
                        fpShadowPolicy: RigShadowPolicy.Off,
                        tpRigActive: true,
                        tpUseLocalHiddenLayer: false,
                        tpShadowPolicy: RigShadowPolicy.On,
                        activeFlashlightSource: isFlashlightEnabled
                            ? FlashlightSocketSource.ThirdPersonWeaponMuzzle
                            : FlashlightSocketSource.None,
                        fpConeMeshActive: false,
                        tpConeMeshActive: isFlashlightEnabled);

                case DualRigPresentationMode.LocalFirstPerson:
                default:
                    return new DualRigVisibilityPlan(
                        fpRigActive: true,
                        fpShadowPolicy: RigShadowPolicy.Off,
                        tpRigActive: true,
                        tpUseLocalHiddenLayer: true,
                        tpShadowPolicy: RigShadowPolicy.ShadowsOnly,
                        activeFlashlightSource: isFlashlightEnabled
                            ? FlashlightSocketSource.FirstPersonMuzzle
                            : FlashlightSocketSource.None,
                        fpConeMeshActive: isFlashlightEnabled,
                        tpConeMeshActive: false);
            }
        }

        public static void ComputeDistributedPitch(
            float clampedCameraPitchDeg,
            in TacticalAimPoseConfig config,
            out float spinePitchDeg,
            out float chestPitchDeg,
            out float headPitchDeg)
        {
            float maxPitch = IsFinite(config.MaxAimPitchDeg) && config.MaxAimPitchDeg > 0f
                ? config.MaxAimPitchDeg
                : 75.0f;

            float safePitch = IsFinite(clampedCameraPitchDeg)
                ? ClampScalar(clampedCameraPitchDeg, -maxPitch, maxPitch)
                : 0f;

            float spineW = IsFinite(config.SpinePitchWeight) && config.SpinePitchWeight > 0f ? config.SpinePitchWeight : 0f;
            float chestW = IsFinite(config.ChestPitchWeight) && config.ChestPitchWeight > 0f ? config.ChestPitchWeight : 0f;
            float headW = IsFinite(config.HeadPitchWeight) && config.HeadPitchWeight > 0f ? config.HeadPitchWeight : 0f;
            float totalW = spineW + chestW + headW;

            if (totalW <= 0.0001f)
            {
                spineW = 0.30f;
                chestW = 0.40f;
                headW = 0.30f;
                totalW = 1.0f;
            }

            float invTotal = 1.0f / totalW;
            spinePitchDeg = safePitch * (spineW * invTotal);
            chestPitchDeg = safePitch * (chestW * invTotal);
            headPitchDeg = safePitch * (headW * invTotal);
        }

        public static Float3 ComputeTacticalWeaponLocalTarget(
            float crouchWeight01,
            float adsWeight01,
            float aimPitchDeg,
            in TacticalAimPoseConfig config)
        {
            float crouch = IsFinite(crouchWeight01) ? ClampScalar(crouchWeight01, 0f, 1f) : 0f;
            float ads = IsFinite(adsWeight01) ? ClampScalar(adsWeight01, 0f, 1f) : 0f;
            float maxPitch = IsFinite(config.MaxAimPitchDeg) && config.MaxAimPitchDeg > 0f
                ? config.MaxAimPitchDeg
                : 75.0f;
            float clampedPitch = IsFinite(aimPitchDeg) ? ClampScalar(aimPitchDeg, -maxPitch, maxPitch) : 0f;

            float standY = IsFinite(config.StandingShoulderHeight) ? config.StandingShoulderHeight : 1.42f;
            float crouchY = IsFinite(config.CrouchShoulderHeight) ? config.CrouchShoulderHeight : 0.98f;
            float reach = IsFinite(config.AimForwardReachMeters) && config.AimForwardReachMeters > 0.05f
                ? config.AimForwardReachMeters
                : 0.46f;
            float rightOffset = IsFinite(config.AimRightShoulderOffset) ? config.AimRightShoulderOffset : 0.14f;

            float shoulderY = standY + (crouchY - standY) * crouch;
            float rightX = rightOffset + (rightOffset * 0.55f - rightOffset) * ads;
            float pitchRad = clampedPitch * DegToRad;
            float forwardZ = MathF.Cos(pitchRad) * reach;
            float targetY = shoulderY - MathF.Sin(pitchRad) * reach;

            return new Float3(rightX, targetY, forwardZ);
        }

        public static float ResolveLocalShadowBackOffsetMeters(in DualRigVisibilityPlan plan)
        {
            return (plan.TpUseLocalHiddenLayer && plan.TpShadowPolicy == RigShadowPolicy.ShadowsOnly)
                ? LocalShadowBackOffsetMeters
                : 0f;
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
