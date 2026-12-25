using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    public enum KillFeedbackType : byte
    {
        StandardKill      = 0,
        CriticalHeadKill  = 1,
        LimbSeverKill     = 2,
        ExplosiveOverkill = 3
    }

    public enum GibBallisticTier : byte
    {
        FastBoneSplinter = 0,
        MediumWetChunk   = 1,
        HeavyLobbedGore  = 2
    }

    public readonly struct Bo6GibBurstSample
    {
        public readonly GibBallisticTier Tier;
        public readonly Float3 LinearVelocity;
        public readonly Float3 AngularVelocityDeg;
        public readonly float ScaleMultiplier;

        public Bo6GibBurstSample(
            GibBallisticTier tier,
            Float3 linearVelocity,
            Float3 angularVelocityDeg,
            float scaleMultiplier)
        {
            Tier = tier;
            LinearVelocity = linearVelocity.Sanitized();
            AngularVelocityDeg = angularVelocityDeg.Sanitized();
            ScaleMultiplier = (!float.IsNaN(scaleMultiplier) && !float.IsInfinity(scaleMultiplier) && scaleMultiplier > 0.05f)
                ? scaleMultiplier
                : 1.0f;
        }
    }

    public readonly struct Bo6KillConfirmOutput
    {
        public readonly KillFeedbackType FeedbackType;
        public readonly float ReliefChimePitch;
        public readonly float HitmarkerScalePunch;
        public readonly float HitmarkerTwistDeg;
        public readonly float FovPulseDeg;
        public readonly float MicroHitstopSec;
        public readonly int GibCount;

        public Bo6KillConfirmOutput(
            KillFeedbackType feedbackType,
            float reliefChimePitch,
            float hitmarkerScalePunch,
            float hitmarkerTwistDeg,
            float fovPulseDeg,
            float microHitstopSec,
            int gibCount)
        {
            FeedbackType = feedbackType;
            ReliefChimePitch = Bo6KillFeelDomain.SanitizeClamp(
                reliefChimePitch,
                KillComboState.MinReliefChimePitch,
                KillComboState.MaxReliefChimePitch,
                KillComboState.StandardBasePitch);
            HitmarkerScalePunch = Bo6KillFeelDomain.SanitizeClamp(hitmarkerScalePunch, 1.0f, 2.5f, 1.0f);
            HitmarkerTwistDeg = Bo6KillFeelDomain.SanitizeClamp(hitmarkerTwistDeg, -45.0f, 45.0f, 0f);
            FovPulseDeg = Bo6KillFeelDomain.SanitizeClamp(fovPulseDeg, -5.0f, 5.0f, 0f);
            MicroHitstopSec = Bo6KillFeelDomain.SanitizeClamp(microHitstopSec, 0f, 0.15f, 0f);
            GibCount = gibCount > 0 ? gibCount : 0;
        }
    }

    public readonly struct Bo6RagdollTorqueImpulse
    {
        public readonly Float3 LinearImpulseNs;
        public readonly Float3 SpinTorqueNms;

        public Bo6RagdollTorqueImpulse(Float3 linearImpulseNs, Float3 spinTorqueNms)
        {
            LinearImpulseNs = linearImpulseNs.Sanitized();
            SpinTorqueNms = spinTorqueNms.Sanitized();
        }
    }

    /// <summary>
    /// Compact 6-byte network payload replicating BO6 explosive gore mode, struck zone,
    /// quantized caliber speed, and quantized bullet direction across 4P co-op (&lt;= 80 KB/s).
    /// </summary>
    public readonly struct Bo6ExplosiveGoreNetPayload : IEquatable<Bo6ExplosiveGoreNetPayload>
    {
        public const int WireSizeBytes = 6;

        public readonly byte FeedbackType;
        public readonly byte StruckZone;
        public readonly byte CaliberSpeedDeciMps;
        public readonly sbyte DirX;
        public readonly sbyte DirY;
        public readonly sbyte DirZ;

        public Bo6ExplosiveGoreNetPayload(
            byte feedbackType,
            byte struckZone,
            byte caliberSpeedDeciMps,
            sbyte dirX,
            sbyte dirY,
            sbyte dirZ)
        {
            FeedbackType = feedbackType;
            StruckZone = struckZone;
            CaliberSpeedDeciMps = caliberSpeedDeciMps;
            DirX = dirX;
            DirY = dirY;
            DirZ = dirZ;
        }

        public static Bo6ExplosiveGoreNetPayload Pack(
            KillFeedbackType feedbackType,
            LimbZone struckZone,
            float caliberBaseSpeedMps,
            Float3 bulletDirWorld)
        {
            Float3 unit = Bo6KillFeelDomain.NormalizeOrForward(bulletDirWorld);
            float safeSpeed = Bo6KillFeelDomain.SanitizeClamp(caliberBaseSpeedMps, 0.5f, 25.0f, Bo6KillFeelDomain.DefaultCaliberSpeedMps);
            int deci = (int)Math.Round(safeSpeed * 10.0f, MidpointRounding.AwayFromZero);
            if (deci < 1) deci = 1;
            if (deci > 255) deci = 255;

            return new Bo6ExplosiveGoreNetPayload(
                (byte)feedbackType,
                (byte)struckZone,
                (byte)deci,
                QuantizeAxis(unit.X),
                QuantizeAxis(unit.Y),
                QuantizeAxis(unit.Z));
        }

        public Float3 UnpackDirection()
        {
            var v = new Float3(DirX / 127.0f, DirY / 127.0f, DirZ / 127.0f);
            return Bo6KillFeelDomain.NormalizeOrForward(v);
        }

        public float UnpackCaliberSpeedMps()
        {
            return CaliberSpeedDeciMps > 0 ? CaliberSpeedDeciMps * 0.1f : Bo6KillFeelDomain.DefaultCaliberSpeedMps;
        }

        public bool Equals(Bo6ExplosiveGoreNetPayload other)
        {
            return FeedbackType == other.FeedbackType
                && StruckZone == other.StruckZone
                && CaliberSpeedDeciMps == other.CaliberSpeedDeciMps
                && DirX == other.DirX
                && DirY == other.DirY
                && DirZ == other.DirZ;
        }

        public override bool Equals(object obj) => obj is Bo6ExplosiveGoreNetPayload other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = FeedbackType.GetHashCode();
                hash = (hash * 397) ^ StruckZone.GetHashCode();
                hash = (hash * 397) ^ CaliberSpeedDeciMps.GetHashCode();
                hash = (hash * 397) ^ DirX.GetHashCode();
                hash = (hash * 397) ^ DirY.GetHashCode();
                hash = (hash * 397) ^ DirZ.GetHashCode();
                return hash;
            }
        }

        private static sbyte QuantizeAxis(float value)
        {
            int q = (int)Math.Round(value * 127.0f, MidpointRounding.AwayFromZero);
            if (q < -127) return -127;
            if (q > 127) return 127;
            return (sbyte)q;
        }
    }

    public struct KillComboState
    {
        public const float ComboWindowSec = 2.20f;
        public const int MaxComboCount = 6;
        public const float StandardBasePitch = 0.94f;
        public const float CriticalBasePitch = 1.04f;
        public const float PitchStepPerCombo = 0.045f;
        public const float MinReliefChimePitch = 0.94f;
        public const float MaxReliefChimePitch = 1.32f;

        public int ComboCount;
        public float WindowRemainingSec;

        public Bo6KillConfirmOutput RegisterKill(KillFeedbackType type, bool reducedCameraShake)
        {
            int effectiveCombo;
            if (!float.IsNaN(WindowRemainingSec) && !float.IsInfinity(WindowRemainingSec) && WindowRemainingSec > 0f)
            {
                int current = ComboCount < 0 ? 0 : (ComboCount > MaxComboCount ? MaxComboCount : ComboCount);
                effectiveCombo = current;
                ComboCount = current + 1 > MaxComboCount ? MaxComboCount : current + 1;
            }
            else
            {
                effectiveCombo = 0;
                ComboCount = 1;
            }

            WindowRemainingSec = ComboWindowSec;

            bool isCrit = type == KillFeedbackType.CriticalHeadKill || type == KillFeedbackType.ExplosiveOverkill;
            float basePitch = isCrit ? CriticalBasePitch : StandardBasePitch;
            float pitch = Bo6KillFeelDomain.SanitizeClamp(
                basePitch + PitchStepPerCombo * effectiveCombo,
                MinReliefChimePitch,
                MaxReliefChimePitch,
                basePitch);

            float scalePunch = isCrit ? Bo6KillFeelDomain.CriticalHitmarkerScalePunch : Bo6KillFeelDomain.StandardHitmarkerScalePunch;
            float twistDeg = isCrit
                ? Bo6KillFeelDomain.CriticalHitmarkerTwistDeg
                : (type == KillFeedbackType.LimbSeverKill ? 6.0f : 0f);
            float fovPulse = isCrit
                ? (reducedCameraShake ? Bo6KillFeelDomain.CriticalFovPulseDeg * Bo6KillFeelDomain.ReducedCameraShakeScale : Bo6KillFeelDomain.CriticalFovPulseDeg)
                : 0f;
            float hitstop = isCrit ? Bo6KillFeelDomain.CriticalMicroHitstopSec : 0f;
            int gibCount = isCrit
                ? Bo6KillFeelDomain.HeadPopGibCount
                : (type == KillFeedbackType.LimbSeverKill ? Bo6KillFeelDomain.LimbSeverGibCount : 0);

            return new Bo6KillConfirmOutput(
                type,
                pitch,
                scalePunch,
                twistDeg,
                fovPulse,
                hitstop,
                gibCount);
        }

        public void Step(float dt)
        {
            float clampedDt = Bo6KillFeelDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            if (float.IsNaN(WindowRemainingSec) || float.IsInfinity(WindowRemainingSec) || WindowRemainingSec <= 0f)
            {
                WindowRemainingSec = 0f;
                ComboCount = 0;
                return;
            }

            WindowRemainingSec -= clampedDt;
            if (WindowRemainingSec <= 0f)
            {
                WindowRemainingSec = 0f;
                ComboCount = 0;
            }
        }

        public void Reset()
        {
            ComboCount = 0;
            WindowRemainingSec = 0f;
        }
    }

    /// <summary>
    /// Pure C# deterministic solver for S-GORE-04: BO6 multi-kill relief chime pitch escalation,
    /// non-linear 3-tier ballistic gib scatter (30% / 50% / 20%), asymmetric ragdoll spin-torque
    /// (&lt;= 9.5 m/s clamp), and critical kill FOV micro-pulse curve. Zero UnityEngine references.
    /// </summary>
    public static class Bo6KillFeelDomain
    {
        public const float MaxStepDtSec = 0.05f;
        public const float MaxRagdollBoneSpeedMps = 9.5f;

        public const float CriticalFovPulseDeg = -0.85f;
        public const float FovPulseTotalDurationSec = 0.11f;
        public const float FovPulsePunchInDurationSec = 0.025f;
        public const float FovPulseReleaseDurationSec = 0.085f;
        public const float ReducedCameraShakeScale = 0.25f;

        public const float CriticalMicroHitstopSec = 0.022f;

        public const int HeadPopGibCount = 10;
        public const int LimbSeverGibCount = 5;

        public const float CriticalHitmarkerScalePunch = 1.55f;
        public const float StandardHitmarkerScalePunch = 1.25f;
        public const float CriticalHitmarkerTwistDeg = 12.0f;
        public const float CriticalHitmarkerDecaySec = 0.18f;

        public const float WetBurstDelaySec = 0.016f;
        public const float ReliefChimeDelaySec = 0.020f;
        public const float FloorDropMinDelaySec = 0.150f;
        public const float FloorDropMaxDelaySec = 0.350f;

        public const float M9CaliberSpeedMps = 5.2f;
        public const float M870CaliberSpeedMps = 8.8f;
        public const float ArcDisruptorCaliberSpeedMps = 7.0f;
        public const float DefaultCaliberSpeedMps = 6.0f;

        private const float DegToRad = 0.017453292519943295f;

        public static float ClampDt(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return 0f;
            return dt > MaxStepDtSec ? MaxStepDtSec : dt;
        }

        public static float GetCaliberBaseSpeedMps(string weaponId)
        {
            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal))
                return M9CaliberSpeedMps;
            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
                return M870CaliberSpeedMps;
            if (string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.Ordinal))
                return ArcDisruptorCaliberSpeedMps;
            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
                return 7.8f;
            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal))
                return 7.4f;
            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.Ordinal))
                return 6.6f;
            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal))
                return 5.6f;

            return DefaultCaliberSpeedMps;
        }

        public static float EvaluateFovPulseDeltaDeg(float elapsedSec, float peakDeltaDeg)
        {
            if (float.IsNaN(elapsedSec) || float.IsInfinity(elapsedSec) ||
                float.IsNaN(peakDeltaDeg) || float.IsInfinity(peakDeltaDeg) ||
                elapsedSec < 0f || elapsedSec >= FovPulseTotalDurationSec ||
                MathF.Abs(peakDeltaDeg) <= 1e-6f)
            {
                return 0f;
            }

            if (elapsedSec <= FovPulsePunchInDurationSec)
            {
                float u = elapsedSec / FovPulsePunchInDurationSec;
                float weight = MathF.Sin(u * (MathF.PI * 0.5f));
                return peakDeltaDeg * weight;
            }

            float v = Clamp01((elapsedSec - FovPulsePunchInDurationSec) / FovPulseReleaseDurationSec);
            float oneMinus = 1.0f - v;
            return peakDeltaDeg * (oneMinus * oneMinus);
        }

        public static GibBallisticTier ResolveGibTier(int gibIndex, int totalCount)
        {
            if (totalCount <= 0)
                return GibBallisticTier.MediumWetChunk;

            int idx = gibIndex < 0 ? 0 : (gibIndex >= totalCount ? totalCount - 1 : gibIndex);
            int tier0Count = (totalCount * 3 + 5) / 10;
            int tier2Count = (totalCount * 2 + 5) / 10;
            if (tier0Count + tier2Count > totalCount)
                tier2Count = Math.Max(0, totalCount - tier0Count);

            if (idx < tier0Count)
                return GibBallisticTier.FastBoneSplinter;
            if (idx >= totalCount - tier2Count)
                return GibBallisticTier.HeavyLobbedGore;
            return GibBallisticTier.MediumWetChunk;
        }

        public static Bo6GibBurstSample ComputeSingleGibSample(
            Float3 bulletDirWorld,
            float caliberBaseSpeedMps,
            int gibIndex,
            int totalCount,
            uint seed)
        {
            Float3 fwd = NormalizeOrForward(bulletDirWorld);
            BuildOrthonormalBasis(fwd, out Float3 right, out Float3 up);

            GibBallisticTier tier = ResolveGibTier(gibIndex, totalCount);
            float safeBase = (IsFinite(caliberBaseSpeedMps) && caliberBaseSpeedMps > 0.2f)
                ? caliberBaseSpeedMps
                : DefaultCaliberSpeedMps;

            uint h = seed ^ ((uint)(gibIndex + 1) * 0x9E3779B9u);
            if (h == 0u)
                h = 0x6D2B79F5u;

            float uAzimuth = NextFloat01(ref h) * 6.2831853f;
            float uRadial = MathF.Sqrt(NextFloat01(ref h));
            float uSpeed = NextFloat01(ref h);
            float uSpin = NextFloat01(ref h);
            float uAxisX = NextFloat01(ref h) * 2f - 1f;
            float uAxisY = NextFloat01(ref h) * 2f - 1f;
            float uAxisZ = NextFloat01(ref h) * 2f - 1f;
            float uScale = NextFloat01(ref h);

            float minSpeedMult;
            float maxSpeedMult;
            float coneHalfAngleDeg;
            float upwardLoft;
            float minSpinDeg;
            float maxSpinDeg;
            float minScale;
            float maxScale;

            switch (tier)
            {
                case GibBallisticTier.FastBoneSplinter:
                    minSpeedMult = 1.35f;
                    maxSpeedMult = 1.75f;
                    coneHalfAngleDeg = 18.0f;
                    upwardLoft = 0.20f;
                    minSpinDeg = 720.0f;
                    maxSpinDeg = 1200.0f;
                    minScale = 0.45f;
                    maxScale = 0.72f;
                    break;

                case GibBallisticTier.HeavyLobbedGore:
                    minSpeedMult = 0.35f;
                    maxSpeedMult = 0.65f;
                    coneHalfAngleDeg = 58.0f;
                    upwardLoft = 0.75f;
                    minSpinDeg = 180.0f;
                    maxSpinDeg = 420.0f;
                    minScale = 1.10f;
                    maxScale = 1.45f;
                    break;

                case GibBallisticTier.MediumWetChunk:
                default:
                    minSpeedMult = 0.75f;
                    maxSpeedMult = 1.25f;
                    coneHalfAngleDeg = 38.0f;
                    upwardLoft = 0.45f;
                    minSpinDeg = 420.0f;
                    maxSpinDeg = 840.0f;
                    minScale = 0.78f;
                    maxScale = 1.15f;
                    break;
            }

            float maxTan = MathF.Tan(coneHalfAngleDeg * DegToRad);
            float radialSpread = uRadial * maxTan;
            Float3 coneOffset = right * (MathF.Cos(uAzimuth) * radialSpread) + up * (MathF.Sin(uAzimuth) * radialSpread);
            Float3 loftVec = new Float3(0f, upwardLoft, 0f);
            Float3 dir = NormalizeOrForward(fwd + loftVec + coneOffset);

            float speedMult = minSpeedMult + (maxSpeedMult - minSpeedMult) * uSpeed;
            Float3 linearVel = dir * (safeBase * speedMult);

            Float3 spinAxis = NormalizeOrForward(new Float3(
                MathF.Abs(uAxisX) < 0.1f ? ((gibIndex & 1) == 0 ? 0.6f : -0.6f) : uAxisX,
                uAxisY,
                uAxisZ));
            float spinSpeed = minSpinDeg + (maxSpinDeg - minSpinDeg) * uSpin;
            Float3 angularVel = spinAxis * spinSpeed;

            float scaleMult = minScale + (maxScale - minScale) * uScale;
            return new Bo6GibBurstSample(tier, linearVel, angularVel, scaleMult);
        }

        public static int ComputeGibBurst(
            Float3 bulletDirWorld,
            float caliberBaseSpeedMps,
            int gibCount,
            uint seed,
            Bo6GibBurstSample[] outputBuffer)
        {
            if (outputBuffer == null || gibCount <= 0)
                return 0;

            int count = gibCount > outputBuffer.Length ? outputBuffer.Length : gibCount;
            for (int i = 0; i < count; i++)
                outputBuffer[i] = ComputeSingleGibSample(bulletDirWorld, caliberBaseSpeedMps, i, count, seed);

            return count;
        }

        public static Bo6RagdollTorqueImpulse ComputeRagdollTorqueImpulse(
            LimbZone struckZone,
            Float3 bulletDirWorld,
            float caliberImpulseNs,
            uint seed)
        {
            Float3 fwd = NormalizeOrForward(bulletDirWorld);
            float safeImpulse = (IsFinite(caliberImpulseNs) && caliberImpulseNs > 0f) ? caliberImpulseNs : 14.0f;

            uint h = seed ^ ((uint)struckZone * 0x9E3779B9u) ^ 0xA511E9B3u;
            if (h == 0u)
                h = 0x6D2B79F5u;
            float uYaw = NextFloat01(ref h) * 2f - 1f;

            float zoneMult;
            float jUp;
            Float3 torque;

            switch (struckZone)
            {
                case LimbZone.LeftUpperArm:
                case LimbZone.LeftForearm:
                    zoneMult = 0.92f;
                    jUp = 2.4f;
                    torque = new Float3(-4.0f, 28.0f, 6.0f);
                    break;

                case LimbZone.RightUpperArm:
                case LimbZone.RightForearm:
                    zoneMult = 0.92f;
                    jUp = 2.4f;
                    torque = new Float3(-4.0f, -28.0f, -6.0f);
                    break;

                case LimbZone.Head:
                    zoneMult = 1.15f;
                    jUp = 4.2f;
                    torque = new Float3(-22.0f, uYaw * 6.0f, 0f);
                    break;

                case LimbZone.LeftLeg:
                case LimbZone.RightLeg:
                    zoneMult = 0.85f;
                    jUp = 3.2f;
                    torque = new Float3(26.0f, struckZone == LimbZone.LeftLeg ? 5.0f : -5.0f, 0f);
                    break;

                case LimbZone.Torso:
                default:
                    zoneMult = 1.0f;
                    jUp = 2.0f;
                    torque = new Float3(-8.0f, uYaw * 8.0f, 0f);
                    break;
            }

            Float3 linearImpulse = fwd * (safeImpulse * zoneMult) + new Float3(0f, jUp, 0f);
            return new Bo6RagdollTorqueImpulse(linearImpulse, torque);
        }

        public static Float3 ClampRagdollVelocity(Float3 velocityMps)
        {
            Float3 s = velocityMps.Sanitized();
            float magSq = s.MagnitudeSquared;
            float maxSq = MaxRagdollBoneSpeedMps * MaxRagdollBoneSpeedMps;
            if (magSq <= maxSq)
                return s;

            float invMag = MaxRagdollBoneSpeedMps / MathF.Sqrt(magSq);
            return s * invMag;
        }

        public static string FormatOutputInvariant(in Bo6KillConfirmOutput output)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "type={0},pitch={1:0.###},scale={2:0.##},gibs={3}",
                output.FeedbackType,
                output.ReliefChimePitch,
                output.HitmarkerScalePunch,
                output.GibCount);
        }

        internal static Float3 NormalizeOrForward(Float3 v)
        {
            Float3 s = v.Sanitized();
            float magSq = s.MagnitudeSquared;
            if (!IsFinite(magSq) || magSq <= 1e-8f)
                return new Float3(0f, 0f, 1f);
            return s * (1.0f / MathF.Sqrt(magSq));
        }

        private static void BuildOrthonormalBasis(Float3 fwd, out Float3 right, out Float3 up)
        {
            Float3 refUp = MathF.Abs(fwd.Y) < 0.92f
                ? new Float3(0f, 1f, 0f)
                : new Float3(1f, 0f, 0f);
            right = NormalizeOrForward(Cross(refUp, fwd));
            up = NormalizeOrForward(Cross(fwd, right));
        }

        private static Float3 Cross(Float3 a, Float3 b)
        {
            return new Float3(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }

        private static float NextFloat01(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFu) / 65535.0f;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float Clamp01(float value)
        {
            if (value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }

        internal static float SanitizeClamp(float value, float min, float max, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return fallback;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
