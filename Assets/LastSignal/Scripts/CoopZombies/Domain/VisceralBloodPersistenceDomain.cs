using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum BloodSplatterEventKind : byte
    {
        Hit = 0,
        Headshot = 1,
        StandardKill = 2,
        HeadPopExplosion = 3,
        LimbSever = 4,
        ExplosiveOverkill = 5,
        MeleeImpact = 6,
        PlayerDamaged = 7
    }

    public readonly struct LensGlintVector
    {
        public readonly float X;
        public readonly float Y;
        public readonly float Z;

        public LensGlintVector(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    public readonly struct LensInertiaOffset2D
    {
        public readonly float X;
        public readonly float Y;

        public LensInertiaOffset2D(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    public readonly struct LensBloodSplatterPlan
    {
        public readonly int DropletCount;
        public readonly float Intensity;
        public readonly float HoldDurationSec;
        public readonly float FadeDurationSec;
        public readonly float DripSpeedPxPerSec;
        public readonly float PeripheralRimAlpha;

        public float TotalDurationSec => HoldDurationSec + FadeDurationSec;

        public LensBloodSplatterPlan(
            int dropletCount,
            float intensity,
            float holdDurationSec,
            float fadeDurationSec,
            float dripSpeedPxPerSec,
            float peripheralRimAlpha)
        {
            DropletCount = dropletCount > 0 ? dropletCount : 0;
            Intensity = VisceralBloodPersistenceDomain.SanitizeClamp01(intensity);
            HoldDurationSec = VisceralBloodPersistenceDomain.SanitizeNonNegative(holdDurationSec);
            FadeDurationSec = VisceralBloodPersistenceDomain.SanitizeNonNegative(fadeDurationSec);
            DripSpeedPxPerSec = VisceralBloodPersistenceDomain.SanitizeNonNegative(dripSpeedPxPerSec);
            PeripheralRimAlpha = VisceralBloodPersistenceDomain.SanitizeClamp01(peripheralRimAlpha);
        }
    }

    public readonly struct FloorBloodPersistencePlan
    {
        public readonly float HoldDurationSec;
        public readonly float FadeDurationSec;
        public readonly float InitialRadiusM;
        public readonly float MaxRadiusM;
        public readonly float ExpandDurationSec;
        public readonly int DripSubSplatterCount;

        public float TotalDurationSec => HoldDurationSec + FadeDurationSec;

        public FloorBloodPersistencePlan(
            float holdDurationSec,
            float fadeDurationSec,
            float initialRadiusM,
            float maxRadiusM,
            float expandDurationSec,
            int dripSubSplatterCount)
        {
            HoldDurationSec = VisceralBloodPersistenceDomain.SanitizeNonNegative(holdDurationSec);
            FadeDurationSec = VisceralBloodPersistenceDomain.SanitizeNonNegative(fadeDurationSec);
            InitialRadiusM = VisceralBloodPersistenceDomain.SanitizeNonNegative(initialRadiusM);
            float safeMax = VisceralBloodPersistenceDomain.SanitizeNonNegative(maxRadiusM);
            MaxRadiusM = safeMax >= InitialRadiusM ? safeMax : InitialRadiusM;
            ExpandDurationSec = VisceralBloodPersistenceDomain.SanitizeNonNegative(expandDurationSec);
            DripSubSplatterCount = dripSubSplatterCount > 0 ? dripSubSplatterCount : 0;
        }
    }

    /// <summary>
    /// Pure C# deterministic envelopes for persistent floor blood pools/drips and
    /// close-proximity dripping camera-lens blood splatters across hits, kills, dismemberments,
    /// explosions, and melee impacts. Zero UnityEngine references, zero allocations.
    /// </summary>
    public static class VisceralBloodPersistenceDomain
    {
        public const float MaxStepDtSec = 0.05f;

        public const float DefaultFloorHoldSec = 150.0f;
        public const float DefaultFloorFadeSec = 30.0f;
        public const float ExplosiveFloorHoldSec = 180.0f;
        public const float ExplosiveFloorFadeSec = 35.0f;
        public const float DripSplatterHoldSec = 120.0f;
        public const float DripSplatterFadeSec = 25.0f;

        public const float LensMaxTriggerDistanceMeters = 2.2f;
        public const float LensCloseDistanceMeters = 2.2f;
        public const float LensPointBlankDistanceMeters = 1.4f;
        public const float LensKillMaxDistanceMeters = 2.2f;
        public const float LensMeleeMaxDistanceMeters = 2.2f;
        public const float LensHitMaxDistanceMeters = 0.0f;
        public const float ImpactSnapDurationSec = 0.038f;
        public const float MaxLensInertiaOffsetPx = 14.0f;

        public const float DefaultLensHoldSec = 0.30f;
        public const float DefaultLensFadeSec = 0.55f;
        public const float HeavyLensHoldSec = 0.42f;
        public const float HeavyLensFadeSec = 0.72f;

        public const float BaseLensDripSpeedPxPerSec = 14.0f;
        public const float MaxLensDripSpeedPxPerSec = 32.0f;

        public static float ClampDt(float dt)
        {
            if (!IsFinite(dt) || dt <= 0f)
                return 0f;
            return dt > MaxStepDtSec ? MaxStepDtSec : dt;
        }

        public static float EvaluateImpactSnapScale(float elapsedSec)
        {
            if (!IsFinite(elapsedSec) || elapsedSec < 0f || elapsedSec >= ImpactSnapDurationSec)
                return 1.0f;

            float u = Clamp01(elapsedSec / ImpactSnapDurationSec);
            float inv = 1.0f - u;
            return 0.90f + 0.10f * (1.0f - inv * inv);
        }

        public static float EvaluateMovementDissipationMultiplier(float angularSpeedDegPerSec, float moveSpeedMps)
        {
            float safeAng = IsFinite(angularSpeedDegPerSec) && angularSpeedDegPerSec > 0f ? angularSpeedDegPerSec : 0f;
            float safeMove = IsFinite(moveSpeedMps) && moveSpeedMps > 0f ? moveSpeedMps : 0f;
            float angT = Clamp01(safeAng / 180.0f);
            float moveT = Clamp01(safeMove / 6.0f);
            return 1.0f + 0.85f * Clamp01(angT * 0.75f + moveT * 0.45f);
        }

        public static LensInertiaOffset2D StepLensInertiaOffset(
            float currentX,
            float currentY,
            float yawDeltaDeg,
            float pitchDeltaDeg,
            float dt)
        {
            float safeX = IsFinite(currentX) ? currentX : 0f;
            float safeY = IsFinite(currentY) ? currentY : 0f;
            float safeYawDelta = IsFinite(yawDeltaDeg) ? yawDeltaDeg : 0f;
            float safePitchDelta = IsFinite(pitchDeltaDeg) ? pitchDeltaDeg : 0f;
            float safeDt = ClampDt(dt);

            if (safeDt > 0f)
            {
                float decay = MathF.Exp(-safeDt * 11.0f);
                safeX = safeX * decay - safeYawDelta * 0.65f;
                safeY = safeY * decay + safePitchDelta * 0.50f;
            }

            float magSq = safeX * safeX + safeY * safeY;
            if (magSq > MaxLensInertiaOffsetPx * MaxLensInertiaOffsetPx)
            {
                float invMag = MaxLensInertiaOffsetPx / MathF.Sqrt(magSq);
                safeX *= invMag;
                safeY *= invMag;
            }

            return new LensInertiaOffset2D(safeX, safeY);
        }

        public static float EvaluateBlackOpsDryDissolve01(float elapsedSec, float holdSec, float fadeSec)
        {
            if (!IsFinite(elapsedSec) || elapsedSec <= 0f)
                return 0f;

            float safeHold = IsFinite(holdSec) && holdSec > 0f ? holdSec : 0f;
            float safeFade = IsFinite(fadeSec) && fadeSec > 0f ? fadeSec : 0f;

            if (safeHold > 0f && elapsedSec <= safeHold)
                return 0.12f * Clamp01(elapsedSec / safeHold);

            if (safeFade <= 1e-5f)
                return 1.0f;

            float fadeElapsed = elapsedSec - safeHold;
            if (fadeElapsed >= safeFade)
                return 1.0f;

            float u = Clamp01(fadeElapsed / safeFade);
            float smooth = u * u * (3.0f - 2.0f * u);
            return 0.12f + 0.88f * smooth;
        }

        public static LensGlintVector ComputeCameraGlintDirection(float cameraYawDeg, float cameraPitchDeg)
        {
            if (!IsFinite(cameraYawDeg) || !IsFinite(cameraPitchDeg))
            {
                const float defX = -0.55f;
                const float defY = 0.72f;
                const float defZ = 0.42f;
                float defInv = 1.0f / MathF.Sqrt(defX * defX + defY * defY + defZ * defZ);
                return new LensGlintVector(defX * defInv, defY * defInv, defZ * defInv);
            }

            float yawRad = cameraYawDeg * (MathF.PI / 180.0f);
            float pitchRad = cameraPitchDeg * (MathF.PI / 180.0f);
            float x = -0.52f + 0.36f * MathF.Sin(yawRad);
            float y = 0.68f + 0.24f * MathF.Sin(pitchRad);
            float z = 0.52f + 0.12f * MathF.Cos(yawRad) * MathF.Cos(pitchRad);
            float invLen = 1.0f / MathF.Sqrt(x * x + y * y + z * z);
            return new LensGlintVector(x * invLen, y * invLen, z * invLen);
        }

        public static float EvaluateHoldFadeAlpha(float elapsedSec, float holdSec, float fadeSec)
        {
            if (!IsFinite(elapsedSec) || elapsedSec < 0f)
                return 0f;

            float safeHold = IsFinite(holdSec) && holdSec > 0f ? holdSec : 0f;
            float safeFade = IsFinite(fadeSec) && fadeSec > 0f ? fadeSec : 0f;

            if (elapsedSec <= safeHold)
                return 1.0f;

            if (safeFade <= 1e-5f)
                return 0f;

            float fadeElapsed = elapsedSec - safeHold;
            if (fadeElapsed >= safeFade)
                return 0f;

            float u = Clamp01(fadeElapsed / safeFade);
            float oneMinus = 1.0f - u;
            return oneMinus * oneMinus;
        }

        public static float EvaluateLensDripOffsetPx(float elapsedSec, float dripSpeedPxPerSec)
        {
            if (!IsFinite(elapsedSec) || elapsedSec <= 0f || !IsFinite(dripSpeedPxPerSec) || dripSpeedPxPerSec <= 0f)
                return 0f;

            return dripSpeedPxPerSec * (elapsedSec * 0.55f + (1.0f - MathF.Exp(-elapsedSec * 1.4f)) * 0.85f);
        }

        public static LensBloodSplatterPlan EvaluateLensSplatter(
            BloodSplatterEventKind kind,
            float distanceMeters,
            bool reducedGore)
        {
            if (reducedGore
                || kind == BloodSplatterEventKind.PlayerDamaged
                || kind == BloodSplatterEventKind.Hit
                || kind == BloodSplatterEventKind.Headshot)
                return default;

            if (!IsFinite(distanceMeters) || distanceMeters < 0f || distanceMeters >= LensMaxTriggerDistanceMeters)
                return default;

            switch (kind)
            {
                case BloodSplatterEventKind.HeadPopExplosion:
                case BloodSplatterEventKind.ExplosiveOverkill:
                {
                    if (distanceMeters < LensPointBlankDistanceMeters)
                    {
                        return new LensBloodSplatterPlan(
                            dropletCount: 6,
                            intensity: 1.0f,
                            holdDurationSec: HeavyLensHoldSec,
                            fadeDurationSec: HeavyLensFadeSec,
                            dripSpeedPxPerSec: 28.0f,
                            peripheralRimAlpha: 0f);
                    }

                    float t = 1.0f - Clamp01((distanceMeters - LensPointBlankDistanceMeters) / (LensMaxTriggerDistanceMeters - LensPointBlankDistanceMeters));
                    return new LensBloodSplatterPlan(
                        dropletCount: 3,
                        intensity: 0.58f + 0.27f * t,
                        holdDurationSec: 0.34f,
                        fadeDurationSec: 0.60f,
                        dripSpeedPxPerSec: 20.0f,
                        peripheralRimAlpha: 0f);
                }

                case BloodSplatterEventKind.MeleeImpact:
                case BloodSplatterEventKind.LimbSever:
                case BloodSplatterEventKind.StandardKill:
                default:
                {
                    bool heavyKill = kind == BloodSplatterEventKind.LimbSever || kind == BloodSplatterEventKind.MeleeImpact;
                    if (distanceMeters < LensPointBlankDistanceMeters)
                    {
                        return new LensBloodSplatterPlan(
                            dropletCount: heavyKill ? 5 : 4,
                            intensity: 0.90f,
                            holdDurationSec: 0.36f,
                            fadeDurationSec: 0.62f,
                            dripSpeedPxPerSec: 22.0f,
                            peripheralRimAlpha: 0f);
                    }

                    float prox = 1.0f - Clamp01((distanceMeters - LensPointBlankDistanceMeters) / (LensMaxTriggerDistanceMeters - LensPointBlankDistanceMeters));
                    return new LensBloodSplatterPlan(
                        dropletCount: 2,
                        intensity: 0.52f + 0.24f * prox,
                        holdDurationSec: 0.28f,
                        fadeDurationSec: 0.52f,
                        dripSpeedPxPerSec: 16.0f,
                        peripheralRimAlpha: 0f);
                }
            }
        }

        public static FloorBloodPersistencePlan EvaluateFloorPersistence(
            BloodSplatterEventKind kind,
            bool reducedGore)
        {
            if (reducedGore)
                return default;

            switch (kind)
            {
                case BloodSplatterEventKind.ExplosiveOverkill:
                case BloodSplatterEventKind.HeadPopExplosion:
                    return new FloorBloodPersistencePlan(
                        holdDurationSec: ExplosiveFloorHoldSec,
                        fadeDurationSec: ExplosiveFloorFadeSec,
                        initialRadiusM: 0.26f,
                        maxRadiusM: 1.25f,
                        expandDurationSec: 1.8f,
                        dripSubSplatterCount: 4);

                case BloodSplatterEventKind.LimbSever:
                    return new FloorBloodPersistencePlan(
                        holdDurationSec: 165.0f,
                        fadeDurationSec: 30.0f,
                        initialRadiusM: 0.24f,
                        maxRadiusM: 1.10f,
                        expandDurationSec: 1.7f,
                        dripSubSplatterCount: 3);

                case BloodSplatterEventKind.StandardKill:
                    return new FloorBloodPersistencePlan(
                        holdDurationSec: DefaultFloorHoldSec,
                        fadeDurationSec: DefaultFloorFadeSec,
                        initialRadiusM: 0.22f,
                        maxRadiusM: 0.92f,
                        expandDurationSec: 1.6f,
                        dripSubSplatterCount: 2);

                case BloodSplatterEventKind.MeleeImpact:
                case BloodSplatterEventKind.Headshot:
                case BloodSplatterEventKind.Hit:
                case BloodSplatterEventKind.PlayerDamaged:
                default:
                    return new FloorBloodPersistencePlan(
                        holdDurationSec: DripSplatterHoldSec,
                        fadeDurationSec: DripSplatterFadeSec,
                        initialRadiusM: 0.16f,
                        maxRadiusM: 0.45f,
                        expandDurationSec: 1.0f,
                        dripSubSplatterCount: 1);
            }
        }

        public static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        public static float SanitizeNonNegative(float v) => (IsFinite(v) && v > 0f) ? v : 0f;

        public static float SanitizeClamp01(float v)
        {
            if (!IsFinite(v) || v <= 0f)
                return 0f;
            return v >= 1f ? 1f : v;
        }

        private static float Clamp01(float value)
        {
            if (value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }
    }
}
