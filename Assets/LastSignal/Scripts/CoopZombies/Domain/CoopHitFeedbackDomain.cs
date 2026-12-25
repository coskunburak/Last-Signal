using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum HitmarkerShapeKind : byte
    {
        None = 0,
        Plus = 1,
        Chevron = 2,
        CrossX = 3,
        BoldCrossX = 4
    }

    public readonly struct RgbaColor : IEquatable<RgbaColor>
    {
        public float R { get; }
        public float G { get; }
        public float B { get; }
        public float A { get; }

        public RgbaColor(float r, float g, float b, float a = 1f)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        public bool Equals(RgbaColor other)
        {
            return R.Equals(other.R) && G.Equals(other.G) && B.Equals(other.B) && A.Equals(other.A);
        }

        public override bool Equals(object obj) => obj is RgbaColor other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = R.GetHashCode();
                hash = (hash * 397) ^ G.GetHashCode();
                hash = (hash * 397) ^ B.GetHashCode();
                hash = (hash * 397) ^ A.GetHashCode();
                return hash;
            }
        }

        public static bool operator ==(RgbaColor left, RgbaColor right) => left.Equals(right);
        public static bool operator !=(RgbaColor left, RgbaColor right) => !left.Equals(right);

        public static float ColorDistanceSq(RgbaColor a, RgbaColor b)
        {
            float dr = a.R - b.R;
            float dg = a.G - b.G;
            float db = a.B - b.B;
            return (dr * dr) + (dg * dg) + (db * db);
        }
    }

    /// <summary>
    /// Deterministic 4-tier hit feedback classifier, hitmarker timing/shape lookup, and colorblind palettes (S010).
    /// </summary>
    public static class HitFeedbackTierResolver
    {
        public static HitFeedbackTier Resolve(bool hit, bool killedOrDismembered, HitZoneKind zone, bool armorMitigated)
        {
            if (!hit)
                return HitFeedbackTier.None;

            if (killedOrDismembered)
                return HitFeedbackTier.KillOrDismember;

            if (zone == HitZoneKind.ArmorVest)
                return HitFeedbackTier.ArmorDeflect;

            if (zone == HitZoneKind.Head || zone == HitZoneKind.BossNodule)
                return HitFeedbackTier.CriticalHead;

            if (armorMitigated)
                return HitFeedbackTier.ArmorDeflect;

            return HitFeedbackTier.Body;
        }

        public static float GetDurationSeconds(HitFeedbackTier tier)
        {
            switch (tier)
            {
                case HitFeedbackTier.Body: return BalanceCatalog.HitmarkerBodySeconds;
                case HitFeedbackTier.ArmorDeflect: return BalanceCatalog.HitmarkerArmorSeconds;
                case HitFeedbackTier.CriticalHead: return BalanceCatalog.HitmarkerCritSeconds;
                case HitFeedbackTier.KillOrDismember: return BalanceCatalog.HitmarkerKillSeconds;
                default: return 0f;
            }
        }

        public static HitmarkerShapeKind GetShape(HitFeedbackTier tier)
        {
            switch (tier)
            {
                case HitFeedbackTier.Body: return HitmarkerShapeKind.Plus;
                case HitFeedbackTier.ArmorDeflect: return HitmarkerShapeKind.Chevron;
                case HitFeedbackTier.CriticalHead: return HitmarkerShapeKind.CrossX;
                case HitFeedbackTier.KillOrDismember: return HitmarkerShapeKind.BoldCrossX;
                default: return HitmarkerShapeKind.None;
            }
        }

        public static RgbaColor GetTierColor(HitFeedbackTier tier, ColorblindPaletteMode mode)
        {
            if (tier == HitFeedbackTier.None)
                return new RgbaColor(0f, 0f, 0f, 0f);

            switch (mode)
            {
                case ColorblindPaletteMode.Protanopia:
                    switch (tier)
                    {
                        case HitFeedbackTier.Body: return new RgbaColor(0.96f, 0.96f, 0.96f, 0.95f);
                        case HitFeedbackTier.ArmorDeflect: return new RgbaColor(0.15f, 0.45f, 0.98f, 0.95f);
                        case HitFeedbackTier.CriticalHead: return new RgbaColor(0.98f, 0.88f, 0.15f, 1.00f);
                        case HitFeedbackTier.KillOrDismember: return new RgbaColor(0.88f, 0.20f, 0.72f, 1.00f);
                        default: return new RgbaColor(0f, 0f, 0f, 0f);
                    }

                case ColorblindPaletteMode.Deuteranopia:
                    switch (tier)
                    {
                        case HitFeedbackTier.Body: return new RgbaColor(0.96f, 0.96f, 0.96f, 0.95f);
                        case HitFeedbackTier.ArmorDeflect: return new RgbaColor(0.34f, 0.70f, 0.92f, 0.95f);
                        case HitFeedbackTier.CriticalHead: return new RgbaColor(0.96f, 0.88f, 0.22f, 1.00f);
                        case HitFeedbackTier.KillOrDismember: return new RgbaColor(0.76f, 0.22f, 0.58f, 1.00f);
                        default: return new RgbaColor(0f, 0f, 0f, 0f);
                    }

                case ColorblindPaletteMode.Tritanopia:
                    switch (tier)
                    {
                        case HitFeedbackTier.Body: return new RgbaColor(0.96f, 0.96f, 0.96f, 0.95f);
                        case HitFeedbackTier.ArmorDeflect: return new RgbaColor(0.12f, 0.78f, 0.78f, 0.95f);
                        case HitFeedbackTier.CriticalHead: return new RgbaColor(1.00f, 0.45f, 0.55f, 1.00f);
                        case HitFeedbackTier.KillOrDismember: return new RgbaColor(0.88f, 0.10f, 0.18f, 1.00f);
                        default: return new RgbaColor(0f, 0f, 0f, 0f);
                    }

                default:
                    switch (tier)
                    {
                        case HitFeedbackTier.Body: return new RgbaColor(0.96f, 0.96f, 0.96f, 0.95f);
                        case HitFeedbackTier.ArmorDeflect: return new RgbaColor(0.72f, 0.76f, 0.80f, 0.95f);
                        case HitFeedbackTier.CriticalHead: return new RgbaColor(1.00f, 0.78f, 0.12f, 1.00f);
                        case HitFeedbackTier.KillOrDismember: return new RgbaColor(0.95f, 0.18f, 0.18f, 1.00f);
                        default: return new RgbaColor(0f, 0f, 0f, 0f);
                    }
            }
        }
    }

    /// <summary>
    /// Zero-GC dynamic crosshair bloom and reticle alpha state driven by weapon ballistics, movement, and ADS (S010).
    /// </summary>
    public sealed class CrosshairBloomDomain
    {
        public const float MinGapPixels = 4f;
        public const float MaxGapPixels = 58f;
        public const float PixelsPerDegree = 7.5f;

        public float CurrentSpreadDegrees { get; private set; }
        public float DynamicKickDegrees { get; private set; }
        public float GapPixels { get; private set; } = MinGapPixels;
        public float CrosshairAlpha { get; private set; } = 1f;

        public void NotifyShot(float recoilPitchDegrees, float spreadDegrees, bool isAiming)
        {
            float safeRecoil = SanitizeNonNegative(recoilPitchDegrees);
            float safeSpread = SanitizeNonNegative(spreadDegrees);
            float kickAdd = Math.Max(0.25f, safeRecoil * (isAiming ? 0.45f : 0.75f));

            DynamicKickDegrees = Math.Min(12f, DynamicKickDegrees + kickAdd);
            CurrentSpreadDegrees = Math.Max(CurrentSpreadDegrees, safeSpread) + kickAdd;
            GapPixels = Clamp(CurrentSpreadDegrees * PixelsPerDegree, MinGapPixels, MaxGapPixels);
        }

        public void Tick(
            float dt,
            WeaponBallisticsSpec spec,
            bool isAiming,
            bool hasDeadEye,
            float adsAmount01,
            float horizontalSpeedMps,
            bool isSprinting,
            bool isGrounded,
            bool hasActiveHitmarker)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                return;

            float clampedAds = Clamp(SanitizeNonNegative(adsAmount01), 0f, 1f);
            float effectiveAds = isAiming && clampedAds <= 0f ? 1f : clampedAds;
            float speed = SanitizeNonNegative(horizontalSpeedMps);

            float hipSpread = spec.GetEffectiveSpreadDegrees(isAiming: false, hasDeadEye: hasDeadEye);
            float adsSpread = spec.GetEffectiveSpreadDegrees(isAiming: true, hasDeadEye: hasDeadEye);
            float baseSpread = hipSpread + (adsSpread - hipSpread) * effectiveAds;

            float moveFactor = Math.Min(1f, speed / 6.5f);
            float moveBloom = moveFactor * 1.15f * (1f - effectiveAds * 0.70f);
            float sprintBloom = isSprinting ? 1.50f * (1f - effectiveAds * 0.85f) : 0f;
            float airBloom = !isGrounded ? 2.25f * (1f - effectiveAds * 0.50f) : 0f;

            float recoveryRate = Math.Max(0.1f, spec.RecoilRecoveryPerSecond);
            DynamicKickDegrees = Math.Max(0f, DynamicKickDegrees - recoveryRate * dt);

            float targetSpread = baseSpread + moveBloom + sprintBloom + airBloom + DynamicKickDegrees;
            if (dt == 0f)
            {
                CurrentSpreadDegrees = targetSpread;
            }
            else
            {
                float blend = Math.Min(1f, 18f * dt);
                CurrentSpreadDegrees += (targetSpread - CurrentSpreadDegrees) * blend;
            }

            GapPixels = Clamp(CurrentSpreadDegrees * PixelsPerDegree, MinGapPixels, MaxGapPixels);

            float baseAlpha = 1f - effectiveAds * 0.85f;
            CrosshairAlpha = hasActiveHitmarker ? Math.Max(0.75f, baseAlpha) : baseAlpha;
        }

        public void Reset()
        {
            CurrentSpreadDegrees = 0f;
            DynamicKickDegrees = 0f;
            GapPixels = MinGapPixels;
            CrosshairAlpha = 1f;
        }

        private static float SanitizeNonNegative(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
                return 0f;
            return value;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public struct FloatingSpToastEntry
    {
        public bool Active;
        public int SpDelta;
        public HitFeedbackTier Tier;
        public ScoreEventKind EventKind;
        public bool IsDoubleSignal;
        public float AgeSeconds;
        public float DurationSeconds;
        public float HorizontalJitterPx;
    }

    /// <summary>
    /// Pre-allocated fixed ring buffer for floating +SP popups with priority-aware FIFO eviction and zero steady-state GC (S010/S032F).
    /// </summary>
    public sealed class FloatingSpToastBuffer
    {
        public const int DefaultCapacity = 16;

        private static readonly float[] StaggerOffsetsPx =
        {
            -14f, 6f, -6f, 14f, -10f, 18f, -2f, 10f
        };

        private readonly FloatingSpToastEntry[] _entries;
        private readonly ulong[] _sequences;
        private int _writeCursor;
        private ulong _sequenceCounter;

        public int Capacity => _entries.Length;
        public int ActiveCount { get; private set; }
        public int TotalPushed { get; private set; }
        public int EvictionCount { get; private set; }

        public FloatingSpToastBuffer(int capacity = DefaultCapacity)
        {
            if (capacity <= 0)
                throw new ArgumentOutOfRangeException(nameof(capacity), "FloatingSpToastBuffer capacity must be positive.");

            _entries = new FloatingSpToastEntry[capacity];
            _sequences = new ulong[capacity];
        }

        public void Push(int spDelta, HitFeedbackTier tier, float durationSeconds = 0.95f)
        {
            ScoreEventKind inferredKind = spDelta < 0
                ? ScoreEventKind.Spend
                : (tier == HitFeedbackTier.CriticalHead
                    ? ScoreEventKind.HeadshotKill
                    : (tier == HitFeedbackTier.KillOrDismember ? ScoreEventKind.BodyKill : ScoreEventKind.BulletHit));

            PushInternal(spDelta, tier, inferredKind, isDoubleSignal: false, durationSeconds: durationSeconds, prioritizeKillsOnEvict: false);
        }

        public void Push(
            int spDelta,
            HitFeedbackTier tier,
            ScoreEventKind eventKind,
            bool isDoubleSignal = false,
            float durationSeconds = -1f)
        {
            PushInternal(spDelta, tier, eventKind, isDoubleSignal, durationSeconds, prioritizeKillsOnEvict: true);
        }

        private void PushInternal(
            int spDelta,
            HitFeedbackTier tier,
            ScoreEventKind eventKind,
            bool isDoubleSignal,
            float durationSeconds,
            bool prioritizeKillsOnEvict)
        {
            int cap = _entries.Length;
            TotalPushed++;
            _sequenceCounter++;

            int targetIndex = -1;
            if (ActiveCount < cap)
            {
                for (int offset = 0; offset < cap; offset++)
                {
                    int idx = (_writeCursor + offset) % cap;
                    if (!_entries[idx].Active)
                    {
                        targetIndex = idx;
                        break;
                    }
                }
            }

            if (targetIndex < 0)
            {
                // Priority FIFO eviction when semantic event kinds are supplied: evict oldest BulletHit first so kill/objective toasts survive sprays.
                ulong oldestHitSeq = ulong.MaxValue;
                int oldestHitIndex = -1;
                ulong oldestAnySeq = ulong.MaxValue;
                int oldestAnyIndex = 0;

                for (int i = 0; i < cap; i++)
                {
                    if (prioritizeKillsOnEvict && _entries[i].EventKind == ScoreEventKind.BulletHit && _sequences[i] < oldestHitSeq)
                    {
                        oldestHitSeq = _sequences[i];
                        oldestHitIndex = i;
                    }
                    if (_sequences[i] < oldestAnySeq)
                    {
                        oldestAnySeq = _sequences[i];
                        oldestAnyIndex = i;
                    }
                }

                targetIndex = (prioritizeKillsOnEvict && oldestHitIndex >= 0) ? oldestHitIndex : oldestAnyIndex;
                EvictionCount++;
            }
            else
            {
                ActiveCount++;
            }

            float jitterPx = StaggerOffsetsPx[(int)((_sequenceCounter - 1UL) % (ulong)StaggerOffsetsPx.Length)];
            float resolvedDuration = durationSeconds > 0f
                ? durationSeconds
                : (eventKind == ScoreEventKind.BulletHit ? 0.55f : 0.85f);

            float safeDuration = float.IsNaN(resolvedDuration) || float.IsInfinity(resolvedDuration)
                ? 0.85f
                : Math.Max(0.05f, resolvedDuration);

            _entries[targetIndex] = new FloatingSpToastEntry
            {
                Active = true,
                SpDelta = spDelta,
                Tier = tier,
                EventKind = eventKind,
                IsDoubleSignal = isDoubleSignal,
                AgeSeconds = 0f,
                DurationSeconds = safeDuration,
                HorizontalJitterPx = jitterPx
            };
            _sequences[targetIndex] = _sequenceCounter;
            _writeCursor = (targetIndex + 1) % cap;
        }

        public void Tick(float dt)
        {
            if (ActiveCount == 0 || float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            for (int i = 0; i < _entries.Length; i++)
            {
                if (!_entries[i].Active)
                    continue;

                _entries[i].AgeSeconds += dt;
                if (_entries[i].AgeSeconds >= _entries[i].DurationSeconds)
                {
                    _entries[i].Active = false;
                    ActiveCount--;
                }
            }
        }

        public FloatingSpToastEntry GetEntry(int index)
        {
            if (index < 0 || index >= _entries.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _entries[index];
        }

        public void Clear()
        {
            for (int i = 0; i < _entries.Length; i++)
            {
                _entries[i] = default;
                _sequences[i] = 0UL;
            }
            ActiveCount = 0;
            _writeCursor = 0;
        }
    }
}
