using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum ArenaMapId : byte
    {
        AshCreek = 0,
        PineRidgeMill = 1,
        BlackwaterClinic = 2
    }

    public readonly struct AcousticOcclusionResult
    {
        public readonly float LowPassCutoffHz;
        public readonly float VolumeScale01;
        public readonly bool ShouldSampleRay;

        public AcousticOcclusionResult(float lowPassHz, float volumeScale01, bool shouldSampleRay)
        {
            LowPassCutoffHz = lowPassHz;
            VolumeScale01 = volumeScale01;
            ShouldSampleRay = shouldSampleRay;
        }
    }

    /// <summary>
    /// Pure C# domain model for 3D acoustic raycast occlusion attenuation, voice capping, and multi-map metadata routing.
    /// </summary>
    public sealed class AcousticOcclusionAndRoutingDomain
    {
        public const int MaxSimultaneousOccludedVoices = 12;
        public const float ClearCutoffHz = 22000f;
        public const float SingleWallCutoffHz = 2600f;
        public const float OccludedCutoffHz = 950f;
        public const float ClearVolumeScale01 = 1.00f;
        public const float SingleWallVolumeScale01 = 0.58f;
        public const float OccludedVolumeScale01 = 0.28f;
        public const float MaxOcclusionCheckDistanceMeters = 32f;
        public const float OcclusionSampleIntervalSeconds = 0.10f;
        public const int MaxRaycastHitsPerEmitter = 4;

        public static bool ShouldSampleOcclusionRay(float distanceMeters, int activeVoiceIndex)
        {
            if (activeVoiceIndex < 0 || activeVoiceIndex >= MaxSimultaneousOccludedVoices)
                return false;

            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters))
                return false;

            return distanceMeters >= 0f && distanceMeters <= MaxOcclusionCheckDistanceMeters;
        }

        public static AcousticOcclusionResult EvaluateOcclusion(
            int obstacleHits,
            float distanceMeters,
            int activeVoiceIndex)
        {
            if (!ShouldSampleOcclusionRay(distanceMeters, activeVoiceIndex))
                return new AcousticOcclusionResult(ClearCutoffHz, ClearVolumeScale01, false);

            if (obstacleHits <= 0)
                return new AcousticOcclusionResult(ClearCutoffHz, ClearVolumeScale01, true);

            if (obstacleHits == 1)
                return new AcousticOcclusionResult(SingleWallCutoffHz, SingleWallVolumeScale01, true);

            return new AcousticOcclusionResult(OccludedCutoffHz, OccludedVolumeScale01, true);
        }

        public static float ComputeNormalizedOcclusion01(int obstacleHits)
        {
            if (obstacleHits <= 0)
                return 0f;

            if (obstacleHits == 1)
                return 0.55f;

            return 1.0f;
        }

        public static float ComputeStaggeredPhaseOffsetSeconds(int voiceSlotIndex)
        {
            int wrapped = ((voiceSlotIndex % MaxSimultaneousOccludedVoices) + MaxSimultaneousOccludedVoices)
                          % MaxSimultaneousOccludedVoices;
            return wrapped * (OcclusionSampleIntervalSeconds / MaxSimultaneousOccludedVoices);
        }

        public static float ComputeSmoothingAlpha(float deltaTimeSeconds, float responseSpeed = 14f)
        {
            if (deltaTimeSeconds <= 0f || responseSpeed <= 0f || float.IsNaN(deltaTimeSeconds) || float.IsInfinity(deltaTimeSeconds))
                return 0f;

            float alpha = 1f - MathF.Exp(-responseSpeed * deltaTimeSeconds);
            if (alpha < 0f)
                return 0f;
            if (alpha > 1f)
                return 1f;
            return alpha;
        }

        public static ArenaFogMood GetDefaultFogMood(ArenaMapId mapId)
        {
            switch (mapId)
            {
                case ArenaMapId.PineRidgeMill:
                    return ArenaFogMood.PineRidgeForest;
                case ArenaMapId.BlackwaterClinic:
                    return ArenaFogMood.BlackwaterClinic;
                case ArenaMapId.AshCreek:
                default:
                    return ArenaFogMood.AshCreekIndustrial;
            }
        }

        public static string GetCanonicalSceneName(ArenaMapId mapId)
        {
            switch (mapId)
            {
                case ArenaMapId.PineRidgeMill:
                    return "CZ_Arena_PineRidgeMill";
                case ArenaMapId.BlackwaterClinic:
                    return "CZ_Arena_BlackwaterClinic";
                case ArenaMapId.AshCreek:
                default:
                    return "CZ_Arena_AshCreek";
            }
        }
    }
}
