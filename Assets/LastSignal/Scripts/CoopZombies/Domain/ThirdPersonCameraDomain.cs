using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum ThirdPersonCameraViewPhase : byte
    {
        Disabled = 0,
        ThirdPersonHip = 1,
        TransitionToFirstPersonAds = 2,
        FirstPersonAds = 3,
        TransitionToThirdPersonHip = 4,
        ThirdPersonAds = 5
    }

    /// <summary>
    /// Configuration for over-the-shoulder (OTS) third-person camera framing, posture offsets,
    /// ADS zoom, wall collision buffering, Ghost Recon TPS-to-1P ADS transitions, and crosshair convergence bounds.
    /// Pure C# domain model with zero UnityEngine dependencies.
    /// </summary>
    public readonly struct ThirdPersonCameraConfig
    {
        public const float DefaultFirstPersonAdsEnterDurationSeconds = 0.165f;
        public const float DefaultFirstPersonAdsExitDurationSeconds = 0.22f;
        public const float DefaultFirstPersonAdsSwapThreshold = 0.72f;
        public const float DefaultFirstPersonAdsExitStartDistanceMeters = 0.46f;

        public readonly float HipRightOffsetMeters;
        public readonly float AdsRightOffsetMeters;
        public readonly float StandPivotHeightMeters;
        public readonly float CrouchPivotHeightMeters;
        public readonly float SlidePivotHeightMeters;
        public readonly float PronePivotHeightMeters;
        public readonly float DownedPivotHeightMeters;

        public readonly float HipDistanceMeters;
        public readonly float AdsDistanceMeters;
        public readonly float SprintDistanceMeters;
        public readonly float ProneDistanceMeters;
        public readonly float DownedDistanceMeters;

        public readonly float HipFovOffsetDegrees;
        public readonly float AdsFovDegrees;
        public readonly float SprintFovOffsetDegrees;

        public readonly float MinPitchDegrees;
        public readonly float MaxPitchDegrees;
        public readonly float CollisionSphereRadiusMeters;
        public readonly float CollisionWallPaddingMeters;
        public readonly float MinCollisionDistanceMeters;
        public readonly float MinConvergenceDistanceMeters;
        public readonly float MaxConvergenceDistanceMeters;

        public readonly float FramingSmoothingSpeed;
        public readonly float CollisionInSpeed;
        public readonly float CollisionOutSpeed;

        public readonly float FirstPersonAdsEnterDurationSeconds;
        public readonly float FirstPersonAdsExitDurationSeconds;
        public readonly float FirstPersonAdsSwapThreshold;
        public readonly float FirstPersonAdsExitStartDistanceMeters;

        public static ThirdPersonCameraConfig Default => new ThirdPersonCameraConfig(
            hipRightOffsetMeters: 0.40f,
            adsRightOffsetMeters: 0.36f,
            standPivotHeightMeters: 1.54f,
            crouchPivotHeightMeters: 1.08f,
            slidePivotHeightMeters: 0.88f,
            pronePivotHeightMeters: 0.52f,
            downedPivotHeightMeters: 0.62f,
            hipDistanceMeters: 1.85f,
            adsDistanceMeters: 1.02f,
            sprintDistanceMeters: 2.15f,
            proneDistanceMeters: 1.65f,
            downedDistanceMeters: 1.75f,
            hipFovOffsetDegrees: -6f,
            adsFovDegrees: 48f,
            sprintFovOffsetDegrees: 4f,
            minPitchDegrees: -70f,
            maxPitchDegrees: 72f,
            collisionSphereRadiusMeters: 0.22f,
            collisionWallPaddingMeters: 0.14f,
            minCollisionDistanceMeters: 0.08f,
            minConvergenceDistanceMeters: 1.5f,
            maxConvergenceDistanceMeters: 120f,
            framingSmoothingSpeed: 12f,
            collisionInSpeed: 32f,
            collisionOutSpeed: 9f);

        public ThirdPersonCameraConfig(
            float hipRightOffsetMeters,
            float adsRightOffsetMeters,
            float standPivotHeightMeters,
            float crouchPivotHeightMeters,
            float slidePivotHeightMeters,
            float pronePivotHeightMeters,
            float downedPivotHeightMeters,
            float hipDistanceMeters,
            float adsDistanceMeters,
            float sprintDistanceMeters,
            float proneDistanceMeters,
            float downedDistanceMeters,
            float hipFovOffsetDegrees,
            float adsFovDegrees,
            float sprintFovOffsetDegrees,
            float minPitchDegrees,
            float maxPitchDegrees,
            float collisionSphereRadiusMeters,
            float collisionWallPaddingMeters,
            float minCollisionDistanceMeters,
            float minConvergenceDistanceMeters,
            float maxConvergenceDistanceMeters,
            float framingSmoothingSpeed,
            float collisionInSpeed,
            float collisionOutSpeed,
            float firstPersonAdsEnterDurationSeconds = DefaultFirstPersonAdsEnterDurationSeconds,
            float firstPersonAdsExitDurationSeconds = DefaultFirstPersonAdsExitDurationSeconds,
            float firstPersonAdsSwapThreshold = DefaultFirstPersonAdsSwapThreshold,
            float firstPersonAdsExitStartDistanceMeters = DefaultFirstPersonAdsExitStartDistanceMeters)
        {
            HipRightOffsetMeters = hipRightOffsetMeters;
            AdsRightOffsetMeters = adsRightOffsetMeters;
            StandPivotHeightMeters = standPivotHeightMeters;
            CrouchPivotHeightMeters = crouchPivotHeightMeters;
            SlidePivotHeightMeters = slidePivotHeightMeters;
            PronePivotHeightMeters = pronePivotHeightMeters;
            DownedPivotHeightMeters = downedPivotHeightMeters;
            HipDistanceMeters = hipDistanceMeters;
            AdsDistanceMeters = adsDistanceMeters;
            SprintDistanceMeters = sprintDistanceMeters;
            ProneDistanceMeters = proneDistanceMeters;
            DownedDistanceMeters = downedDistanceMeters;
            HipFovOffsetDegrees = hipFovOffsetDegrees;
            AdsFovDegrees = adsFovDegrees;
            SprintFovOffsetDegrees = sprintFovOffsetDegrees;
            MinPitchDegrees = minPitchDegrees;
            MaxPitchDegrees = maxPitchDegrees;
            CollisionSphereRadiusMeters = collisionSphereRadiusMeters;
            CollisionWallPaddingMeters = collisionWallPaddingMeters;
            MinCollisionDistanceMeters = minCollisionDistanceMeters;
            MinConvergenceDistanceMeters = minConvergenceDistanceMeters;
            MaxConvergenceDistanceMeters = maxConvergenceDistanceMeters;
            FramingSmoothingSpeed = framingSmoothingSpeed;
            CollisionInSpeed = collisionInSpeed;
            CollisionOutSpeed = collisionOutSpeed;
            FirstPersonAdsEnterDurationSeconds = firstPersonAdsEnterDurationSeconds;
            FirstPersonAdsExitDurationSeconds = firstPersonAdsExitDurationSeconds;
            FirstPersonAdsSwapThreshold = firstPersonAdsSwapThreshold;
            FirstPersonAdsExitStartDistanceMeters = firstPersonAdsExitStartDistanceMeters;
        }
    }

    /// <summary>
    /// Frame input snapshot describing posture and aiming state for the TPS camera solver.
    /// </summary>
    public readonly struct ThirdPersonCameraInput
    {
        public readonly float DeltaTime;
        public readonly float PitchDegrees;
        public readonly float AdsAmount;
        public readonly bool IsSprinting;
        public readonly bool IsCrouching;
        public readonly bool IsSliding;
        public readonly bool IsProne;
        public readonly bool IsDowned;
        public readonly float BaseFovDegrees;
        public readonly bool WantsFirstPersonAds;
        public readonly float ShoulderSideSign;

        public ThirdPersonCameraInput(
            float deltaTime,
            float pitchDegrees,
            float adsAmount,
            bool isSprinting,
            bool isCrouching,
            bool isSliding,
            bool isProne,
            bool isDowned,
            float baseFovDegrees,
            bool wantsFirstPersonAds = false,
            float shoulderSideSign = 1f)
        {
            DeltaTime = deltaTime;
            PitchDegrees = pitchDegrees;
            AdsAmount = adsAmount;
            IsSprinting = isSprinting;
            IsCrouching = isCrouching;
            IsSliding = isSliding;
            IsProne = isProne;
            IsDowned = isDowned;
            BaseFovDegrees = baseFovDegrees;
            WantsFirstPersonAds = wantsFirstPersonAds;
            ShoulderSideSign = shoulderSideSign < 0f ? -1f : 1f;
        }
    }

    /// <summary>
    /// Persistent smoothing state for the TPS camera solver.
    /// </summary>
    public struct ThirdPersonCameraState
    {
        public Float3 SmoothedPivotOffset;
        public float SmoothedDesiredDistance;
        public float SmoothedCollisionDistance;
        public float SmoothedFovDegrees;
        public float SmoothedShoulderSign;
        public float FirstPersonAdsBlend01;
        public ThirdPersonCameraViewPhase Phase;
        public bool IsInitialized;

        public void Reset()
        {
            SmoothedPivotOffset = default;
            SmoothedDesiredDistance = 0f;
            SmoothedCollisionDistance = 0f;
            SmoothedFovDegrees = 0f;
            SmoothedShoulderSign = 1f;
            FirstPersonAdsBlend01 = 0f;
            Phase = ThirdPersonCameraViewPhase.Disabled;
            IsInitialized = false;
        }
    }

    /// <summary>
    /// Output pose parameters produced by <see cref="ThirdPersonCameraDomain.Step"/>.
    /// </summary>
    public readonly struct ThirdPersonCameraSolveResult
    {
        public readonly Float3 LocalPivotOffset;
        public readonly float DesiredDistanceMeters;
        public readonly float ClampedPitchDegrees;
        public readonly float TargetFovDegrees;
        public readonly ThirdPersonCameraViewPhase Phase;
        public readonly float FirstPersonAdsBlend01;

        public bool UseFirstPersonPresentation => Phase == ThirdPersonCameraViewPhase.FirstPersonAds;

        public ThirdPersonCameraSolveResult(
            Float3 localPivotOffset,
            float desiredDistanceMeters,
            float clampedPitchDegrees,
            float targetFovDegrees,
            ThirdPersonCameraViewPhase phase = ThirdPersonCameraViewPhase.ThirdPersonHip,
            float firstPersonAdsBlend01 = 0f)
        {
            LocalPivotOffset = localPivotOffset;
            DesiredDistanceMeters = desiredDistanceMeters;
            ClampedPitchDegrees = clampedPitchDegrees;
            TargetFovDegrees = targetFovDegrees;
            Phase = phase;
            FirstPersonAdsBlend01 = firstPersonAdsBlend01;
        }
    }

    /// <summary>
    /// Pure mathematical solver for over-the-shoulder TPS camera framing, pitch limits,
    /// collision distance smoothing, Ghost Recon TPS-to-1P ADS transitions, and crosshair target convergence.
    /// </summary>
    public static class ThirdPersonCameraDomain
    {
        public static float ClampPitch(float pitchDegrees, ThirdPersonCameraConfig config)
        {
            if (float.IsNaN(pitchDegrees) || float.IsInfinity(pitchDegrees))
                return 0f;

            if (pitchDegrees < config.MinPitchDegrees)
                return config.MinPitchDegrees;

            if (pitchDegrees > config.MaxPitchDegrees)
                return config.MaxPitchDegrees;

            return pitchDegrees;
        }

        public static float NormalizeDegrees360(float angleDeg)
        {
            if (float.IsNaN(angleDeg) || float.IsInfinity(angleDeg))
                return 0f;

            float wrapped = angleDeg % 360f;
            if (wrapped < 0f)
                wrapped += 360f;
            return wrapped;
        }

        public static float DeltaAngleDegrees(float currentDeg, float targetDeg)
        {
            float diff = NormalizeDegrees360(targetDeg - currentDeg);
            if (diff > 180f)
                diff -= 360f;
            return diff;
        }

        public static float MoveTowardsAngleDegrees(float currentDeg, float targetDeg, float maxDeltaDeg)
        {
            if (maxDeltaDeg <= 0f || float.IsNaN(maxDeltaDeg) || float.IsInfinity(maxDeltaDeg))
                return NormalizeDegrees360(currentDeg);

            float delta = DeltaAngleDegrees(currentDeg, targetDeg);
            if (Math.Abs(delta) <= maxDeltaDeg)
                return NormalizeDegrees360(targetDeg);

            return NormalizeDegrees360(currentDeg + Math.Sign(delta) * maxDeltaDeg);
        }

        public static float StepCameraOrbitYaw(float currentCameraYawDeg, float deltaYawDeg)
        {
            float safeDelta = SanitizeFinite(deltaYawDeg, 0f);
            return NormalizeDegrees360(currentCameraYawDeg + safeDelta);
        }

        public static bool ResolveTacticalThirdPersonBodyOrientation(
            float currentBodyYawDeg,
            float cameraYawDeg,
            float moveBasisYawDeg,
            bool isFreeLooking,
            bool isCombatLocked,
            bool isProne,
            out float targetBodyYawDeg,
            out float turnSpeedDegPerSec)
        {
            if (isFreeLooking && !isCombatLocked)
            {
                targetBodyYawDeg = NormalizeDegrees360(moveBasisYawDeg);
                turnSpeedDegPerSec = 0f;
                return false;
            }

            targetBodyYawDeg = NormalizeDegrees360(cameraYawDeg);
            turnSpeedDegPerSec = isProne ? 320f : 1440f;
            return true;
        }

        public static bool ResolveSurroundeadBodyOrientation(
            float currentBodyYawDeg,
            float cameraYawDeg,
            float moveBasisYawDeg,
            float moveInputX,
            float moveInputZ,
            bool isCombatLocked,
            bool isProne,
            out float targetBodyYawDeg,
            out float turnSpeedDegPerSec)
        {
            return ResolveTacticalThirdPersonBodyOrientation(
                currentBodyYawDeg,
                cameraYawDeg,
                moveBasisYawDeg,
                isFreeLooking: false,
                isCombatLocked: isCombatLocked,
                isProne: isProne,
                out targetBodyYawDeg,
                out turnSpeedDegPerSec);
        }

        public static ThirdPersonCameraSolveResult Step(
            ref ThirdPersonCameraState state,
            in ThirdPersonCameraInput input,
            in ThirdPersonCameraConfig config)
        {
            float dt = float.IsNaN(input.DeltaTime) || float.IsInfinity(input.DeltaTime) || input.DeltaTime < 0f
                ? 0f
                : Math.Min(input.DeltaTime, 0.1f);

            float ads = Clamp01(input.AdsAmount);
            float baseFov = float.IsNaN(input.BaseFovDegrees) || float.IsInfinity(input.BaseFovDegrees) || input.BaseFovDegrees < 30f
                ? 78f
                : input.BaseFovDegrees;

            float targetShoulderSign = input.ShoulderSideSign < 0f ? -1f : 1f;
            float enterDur = Math.Max(0.01f, config.FirstPersonAdsEnterDurationSeconds);
            float exitDur = Math.Max(0.01f, config.FirstPersonAdsExitDurationSeconds);
            float swapThreshold = Clamp01(config.FirstPersonAdsSwapThreshold > 0.01f
                ? config.FirstPersonAdsSwapThreshold
                : ThirdPersonCameraConfig.DefaultFirstPersonAdsSwapThreshold);
            float exitStartDist = Math.Max(config.MinCollisionDistanceMeters, config.FirstPersonAdsExitStartDistanceMeters > 0.01f
                ? config.FirstPersonAdsExitStartDistanceMeters
                : ThirdPersonCameraConfig.DefaultFirstPersonAdsExitStartDistanceMeters);

            if (!state.IsInitialized)
            {
                state.SmoothedShoulderSign = targetShoulderSign;
                state.FirstPersonAdsBlend01 = input.WantsFirstPersonAds ? 1f : 0f;
            }
            else if (dt <= 0f)
            {
                state.SmoothedShoulderSign = targetShoulderSign;
                state.FirstPersonAdsBlend01 = input.WantsFirstPersonAds ? 1f : 0f;
            }
            else
            {
                float shoulderAlpha = 1f - (float)Math.Exp(-Math.Max(0.01f, config.FramingSmoothingSpeed) * dt);
                state.SmoothedShoulderSign = Lerp(state.SmoothedShoulderSign, targetShoulderSign, shoulderAlpha);

                if (input.WantsFirstPersonAds)
                {
                    state.FirstPersonAdsBlend01 = Math.Min(1f, state.FirstPersonAdsBlend01 + (dt / enterDur));
                }
                else
                {
                    if (state.Phase == ThirdPersonCameraViewPhase.FirstPersonAds)
                    {
                        state.FirstPersonAdsBlend01 = swapThreshold;
                        state.SmoothedCollisionDistance = exitStartDist;
                        state.SmoothedDesiredDistance = exitStartDist;
                    }
                    state.FirstPersonAdsBlend01 = Math.Max(0f, state.FirstPersonAdsBlend01 - (dt / exitDur));
                }
            }

            ThirdPersonCameraViewPhase phase;
            if (input.WantsFirstPersonAds)
            {
                phase = state.FirstPersonAdsBlend01 >= swapThreshold
                    ? ThirdPersonCameraViewPhase.FirstPersonAds
                    : ThirdPersonCameraViewPhase.TransitionToFirstPersonAds;
            }
            else if (state.FirstPersonAdsBlend01 > 0.01f)
            {
                phase = ThirdPersonCameraViewPhase.TransitionToThirdPersonHip;
            }
            else
            {
                phase = ads > 0.15f
                    ? ThirdPersonCameraViewPhase.ThirdPersonAds
                    : ThirdPersonCameraViewPhase.ThirdPersonHip;
            }
            state.Phase = phase;

            float baseRight = Lerp(config.HipRightOffsetMeters, config.AdsRightOffsetMeters, ads) * state.SmoothedShoulderSign;
            float baseHeight = ResolveTargetPivotHeight(input, config);
            float baseDistance = ResolveTargetDistance(input, ads, config);
            float baseTargetFov = ResolveTargetFov(input, ads, baseFov, config);

            float tNorm = Clamp01(state.FirstPersonAdsBlend01 / Math.Max(0.01f, swapThreshold));
            float tPullIn;
            if (phase == ThirdPersonCameraViewPhase.TransitionToFirstPersonAds || phase == ThirdPersonCameraViewPhase.FirstPersonAds)
            {
                tPullIn = tNorm * tNorm * (3f - 2f * tNorm);
            }
            else if (phase == ThirdPersonCameraViewPhase.TransitionToThirdPersonHip)
            {
                float outNorm = 1f - tNorm;
                float inv = 1f - outNorm;
                float easedOut = 1f - inv * inv * inv;
                tPullIn = 1f - easedOut;
            }
            else
            {
                tPullIn = 0f;
            }

            float targetRight = Lerp(baseRight, 0f, tPullIn);
            float targetHeight = Lerp(baseHeight, baseHeight + 0.03f, tPullIn);
            float targetDistance = Lerp(baseDistance, exitStartDist, tPullIn);
            float targetFov = Lerp(baseTargetFov, config.AdsFovDegrees, tPullIn);

            Float3 targetPivot = new Float3(targetRight, targetHeight, 0f);

            if (!state.IsInitialized || dt <= 0f)
            {
                state.SmoothedPivotOffset = targetPivot;
                state.SmoothedDesiredDistance = targetDistance;
                state.SmoothedCollisionDistance = targetDistance;
                state.SmoothedFovDegrees = targetFov;
                state.IsInitialized = true;
            }
            else
            {
                float alpha = 1f - (float)Math.Exp(-Math.Max(0.01f, config.FramingSmoothingSpeed) * dt);
                bool isTransitioningAds = phase == ThirdPersonCameraViewPhase.TransitionToFirstPersonAds
                    || phase == ThirdPersonCameraViewPhase.TransitionToThirdPersonHip;

                state.SmoothedPivotOffset = new Float3(
                    isTransitioningAds ? targetPivot.X : Lerp(state.SmoothedPivotOffset.X, targetPivot.X, alpha),
                    Lerp(state.SmoothedPivotOffset.Y, targetPivot.Y, alpha),
                    Lerp(state.SmoothedPivotOffset.Z, targetPivot.Z, alpha));
                state.SmoothedDesiredDistance = isTransitioningAds
                    ? targetDistance
                    : Lerp(state.SmoothedDesiredDistance, targetDistance, alpha);
                state.SmoothedFovDegrees = phase == ThirdPersonCameraViewPhase.TransitionToFirstPersonAds
                    ? targetFov
                    : Lerp(state.SmoothedFovDegrees, targetFov, alpha);
            }

            float clampedPitch = ClampPitch(input.PitchDegrees, config);
            return new ThirdPersonCameraSolveResult(
                state.SmoothedPivotOffset.Sanitized(),
                Math.Max(config.MinCollisionDistanceMeters, state.SmoothedDesiredDistance),
                clampedPitch,
                Math.Clamp(state.SmoothedFovDegrees, 35f, 115f),
                phase,
                state.FirstPersonAdsBlend01);
        }

        public static float StepCollisionDistance(
            ref ThirdPersonCameraState state,
            float targetDistanceMeters,
            float deltaTime,
            in ThirdPersonCameraConfig config)
        {
            float clampedTarget = Math.Clamp(
                SanitizeFinite(targetDistanceMeters, config.HipDistanceMeters),
                config.MinCollisionDistanceMeters,
                Math.Max(config.MinCollisionDistanceMeters, config.HipDistanceMeters * 2f));

            float dt = float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime <= 0f
                ? 0f
                : Math.Min(deltaTime, 0.1f);

            if (!state.IsInitialized || dt <= 0f)
            {
                state.SmoothedCollisionDistance = clampedTarget;
                return clampedTarget;
            }

            float speed = clampedTarget < state.SmoothedCollisionDistance
                ? config.CollisionInSpeed
                : config.CollisionOutSpeed;
            float alpha = 1f - (float)Math.Exp(-Math.Max(0.01f, speed) * dt);
            state.SmoothedCollisionDistance = Lerp(state.SmoothedCollisionDistance, clampedTarget, alpha);
            return Math.Max(config.MinCollisionDistanceMeters, state.SmoothedCollisionDistance);
        }

        public static float ResolveConvergenceDistance(
            bool hasHit,
            float hitDistanceFromRayOrigin,
            float cameraToPivotForwardDistance,
            in ThirdPersonCameraConfig config)
        {
            float minDist = Math.Max(0.5f, config.MinConvergenceDistanceMeters);
            float maxDist = Math.Max(minDist + 1f, config.MaxConvergenceDistanceMeters);

            if (!hasHit || float.IsNaN(hitDistanceFromRayOrigin) || float.IsInfinity(hitDistanceFromRayOrigin))
                return maxDist;

            float camPivotOffset = float.IsNaN(cameraToPivotForwardDistance) || float.IsInfinity(cameraToPivotForwardDistance)
                ? 0f
                : Math.Max(0f, cameraToPivotForwardDistance);

            float forwardDist = hitDistanceFromRayOrigin - camPivotOffset;
            if (forwardDist < minDist)
                return minDist;

            return Math.Min(hitDistanceFromRayOrigin, maxDist);
        }

        private static float ResolveTargetPivotHeight(in ThirdPersonCameraInput input, in ThirdPersonCameraConfig config)
        {
            if (input.IsDowned)
                return config.DownedPivotHeightMeters;
            if (input.IsProne)
                return config.PronePivotHeightMeters;
            if (input.IsSliding)
                return config.SlidePivotHeightMeters;
            if (input.IsCrouching)
                return config.CrouchPivotHeightMeters;
            return config.StandPivotHeightMeters;
        }

        private static float ResolveTargetDistance(
            in ThirdPersonCameraInput input,
            float ads,
            in ThirdPersonCameraConfig config)
        {
            float nonAdsDistance = config.HipDistanceMeters;
            if (input.IsDowned)
                nonAdsDistance = config.DownedDistanceMeters;
            else if (input.IsProne)
                nonAdsDistance = config.ProneDistanceMeters;
            else if (input.IsSprinting)
                nonAdsDistance = config.SprintDistanceMeters;

            return Lerp(nonAdsDistance, config.AdsDistanceMeters, ads);
        }

        private static float ResolveTargetFov(
            in ThirdPersonCameraInput input,
            float ads,
            float baseFov,
            in ThirdPersonCameraConfig config)
        {
            float nonAdsFov = baseFov + config.HipFovOffsetDegrees;
            if (input.IsSprinting && !input.IsDowned && !input.IsProne)
                nonAdsFov += config.SprintFovOffsetDegrees;

            return Lerp(nonAdsFov, config.AdsFovDegrees, ads);
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return 0f;
            if (value < 0f)
                return 0f;
            if (value > 1f)
                return 1f;
            return value;
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        private static float SanitizeFinite(float value, float fallback)
            => float.IsNaN(value) || float.IsInfinity(value) ? fallback : value;
    }
}
