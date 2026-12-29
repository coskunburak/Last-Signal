namespace LastSignal.CoopZombies.Domain
{
    public enum SpatialImpulseKind : byte
    {
        FragExplosion = 0,
        MolotovIgnition = 1,
        SignalHuskRoar = 2,
        HowlerScream = 3,
        ZombieHeavyHit = 4,
        ExfilArrivalRumble = 5,
        BarricadePlankSlam = 6,
        BarricadePlankTear = 7
    }

    public readonly struct SpatialImpulseSpec
    {
        public readonly SpatialImpulseKind Kind;
        public readonly float BaseAmplitude;
        public readonly float MaxRadiusMeters;
        public readonly float DurationSeconds;
        public readonly float MinIntervalSeconds;

        public SpatialImpulseSpec(
            SpatialImpulseKind kind,
            float baseAmplitude,
            float maxRadiusMeters,
            float durationSeconds,
            float minIntervalSeconds)
        {
            Kind = kind;
            BaseAmplitude = baseAmplitude;
            MaxRadiusMeters = maxRadiusMeters;
            DurationSeconds = durationSeconds;
            MinIntervalSeconds = minIntervalSeconds;
        }
    }

    /// <summary>
    /// Deterministic distance falloff, per-kind throttle, ADS attenuation, and soft-clamp safety math
    /// for 3D world-space camera shockwaves.
    /// </summary>
    public sealed class SpatialTraumaImpulseDomain
    {
        public const float MaxPositionOffsetMeters = 0.085f;
        public const float MaxRotationDegrees = 4.5f;
        public const float AdsAttenuationMultiplier = 0.55f;
        public const float AdsAttenuationThreshold = 0.5f;
        public const int KindCount = 8;

        private readonly float[] _lastTriggerTimes = new float[KindCount];

        public SpatialTraumaImpulseDomain()
        {
            Reset();
        }

        public static SpatialImpulseSpec GetSpec(SpatialImpulseKind kind)
        {
            switch (kind)
            {
                case SpatialImpulseKind.FragExplosion:
                    return new SpatialImpulseSpec(kind, 1.00f, 28f, 0.42f, 0.10f);
                case SpatialImpulseKind.MolotovIgnition:
                    return new SpatialImpulseSpec(kind, 0.45f, 12f, 0.24f, 0.15f);
                case SpatialImpulseKind.SignalHuskRoar:
                    return new SpatialImpulseSpec(kind, 0.85f, 32f, 0.65f, 0.50f);
                case SpatialImpulseKind.HowlerScream:
                    return new SpatialImpulseSpec(kind, 0.55f, 24f, 0.45f, 0.35f);
                case SpatialImpulseKind.ZombieHeavyHit:
                    return new SpatialImpulseSpec(kind, 0.65f, 4f, 0.18f, 0.12f);
                case SpatialImpulseKind.ExfilArrivalRumble:
                    return new SpatialImpulseSpec(kind, 0.50f, 50f, 0.85f, 0.40f);
                case SpatialImpulseKind.BarricadePlankSlam:
                    return new SpatialImpulseSpec(kind, 0.42f, 5.5f, 0.16f, 0.07f);
                case SpatialImpulseKind.BarricadePlankTear:
                    return new SpatialImpulseSpec(kind, 0.56f, 7.5f, 0.20f, 0.10f);
                default:
                    return default;
            }
        }

        public static float ComputeAdsScale(float adsAmount01)
        {
            if (float.IsNaN(adsAmount01) || float.IsInfinity(adsAmount01))
                return 1f;

            float ads = adsAmount01 < 0f ? 0f : (adsAmount01 > 1f ? 1f : adsAmount01);
            return ads > AdsAttenuationThreshold ? AdsAttenuationMultiplier : 1f;
        }

        public float ComputeAttenuatedGain(
            SpatialImpulseKind kind,
            float distanceMeters,
            float cameraMotionScale01,
            float adsAmount01,
            float simTime)
        {
            int index = (int)kind;
            if (index < 0 || index >= KindCount)
                return 0f;

            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) ||
                float.IsNaN(cameraMotionScale01) || float.IsInfinity(cameraMotionScale01) ||
                float.IsNaN(simTime) || float.IsInfinity(simTime))
            {
                return 0f;
            }

            float motionScale = cameraMotionScale01 < 0f ? 0f : (cameraMotionScale01 > 1f ? 1f : cameraMotionScale01);
            if (motionScale <= 0f)
                return 0f;

            SpatialImpulseSpec spec = GetSpec(kind);
            if (spec.MaxRadiusMeters <= 0f || spec.BaseAmplitude <= 0f)
                return 0f;

            float clampedDist = distanceMeters < 0f ? 0f : distanceMeters;
            if (clampedDist >= spec.MaxRadiusMeters)
                return 0f;

            if (simTime - _lastTriggerTimes[index] < spec.MinIntervalSeconds)
                return 0f;

            _lastTriggerTimes[index] = simTime;

            float norm = 1f - (clampedDist / spec.MaxRadiusMeters);
            float falloff = norm * norm;
            float adsScale = ComputeAdsScale(adsAmount01);

            return spec.BaseAmplitude * falloff * adsScale * motionScale;
        }

        public static float SoftClamp(float value, float limit)
        {
            if (limit <= 0f || float.IsNaN(limit) || float.IsInfinity(limit) || float.IsNaN(value))
                return 0f;

            if (float.IsInfinity(value))
                return value < 0f ? -limit : limit;

            float abs = value < 0f ? -value : value;
            float knee = limit * 0.7f;
            if (abs <= knee)
                return value;

            float excess = abs - knee;
            float range = limit * 0.3f;
            float clamped = knee + range * (excess / (excess + range));
            return value < 0f ? -clamped : clamped;
        }

        public void Reset()
        {
            for (int i = 0; i < _lastTriggerTimes.Length; i++)
                _lastTriggerTimes[i] = -100f;
        }
    }
}
