using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum WallBloodArchetypeRow : byte
    {
        FineMistRadial = 0,
        CastOffWhipArc = 1,
        ObliqueSplashFan = 2,
        HeavyViscousOoze = 3
    }

    public enum FloorBloodArchetypeRow : byte
    {
        DirectionalCometSpray = 0,
        ChaoticScatterField = 1,
        ExpandingCorpsePool = 2,
        CrawlerDragSmear = 3
    }

    /// <summary>
    /// Fixed 8-byte zero-GC shuffle-bag tracking 8 (tileInRow 0..3, mirror 0..1) variants per atlas row.
    /// Guarantees zero consecutive duplicate (tileIndex, mirrorHorizontal) draws and visits all 8 variants
    /// within every 8 draws per row.
    /// </summary>
    public struct BloodTileShuffleBag
    {
        private byte _mask0;
        private byte _mask1;
        private byte _mask2;
        private byte _mask3;
        private byte _lastPlusOne0;
        private byte _lastPlusOne1;
        private byte _lastPlusOne2;
        private byte _lastPlusOne3;

        public void NextVariant(int rowIndex, uint seed, out int tileIndex, out bool mirrorHorizontal)
        {
            int row = rowIndex < 0 ? 0 : (rowIndex > 3 ? 3 : rowIndex);
            GetRowState(row, out byte mask, out byte lastPlusOne);

            bool refilled = false;
            if (mask == 0)
            {
                mask = 0xFF;
                refilled = true;
            }

            byte candidateMask = mask;
            if (refilled && lastPlusOne > 0 && lastPlusOne <= 8)
            {
                byte withoutLast = (byte)(mask & ~(1 << (lastPlusOne - 1)));
                if (withoutLast != 0)
                    candidateMask = withoutLast;
            }

            int availCount = PopCountByte(candidateMask);
            uint h = MixSeed(seed, row * 37 + availCount * 13 + lastPlusOne);
            int pickOrdinal = availCount > 1 ? (int)(h % (uint)availCount) : 0;

            int chosenSlot = 0;
            int seen = 0;
            for (int bit = 0; bit < 8; bit++)
            {
                if ((candidateMask & (1 << bit)) == 0)
                    continue;
                if (seen == pickOrdinal)
                {
                    chosenSlot = bit;
                    break;
                }
                seen++;
            }

            mask = (byte)(mask & ~(1 << chosenSlot));
            lastPlusOne = (byte)(chosenSlot + 1);
            SetRowState(row, mask, lastPlusOne);

            int tileInRow = chosenSlot & 3;
            mirrorHorizontal = (chosenSlot & 4) != 0;
            tileIndex = row * 4 + tileInRow;
        }

        private void GetRowState(int row, out byte mask, out byte lastPlusOne)
        {
            switch (row)
            {
                case 0: mask = _mask0; lastPlusOne = _lastPlusOne0; break;
                case 1: mask = _mask1; lastPlusOne = _lastPlusOne1; break;
                case 2: mask = _mask2; lastPlusOne = _lastPlusOne2; break;
                default: mask = _mask3; lastPlusOne = _lastPlusOne3; break;
            }
        }

        private void SetRowState(int row, byte mask, byte lastPlusOne)
        {
            switch (row)
            {
                case 0: _mask0 = mask; _lastPlusOne0 = lastPlusOne; break;
                case 1: _mask1 = mask; _lastPlusOne1 = lastPlusOne; break;
                case 2: _mask2 = mask; _lastPlusOne2 = lastPlusOne; break;
                default: _mask3 = mask; _lastPlusOne3 = lastPlusOne; break;
            }
        }

        private static int PopCountByte(byte value)
        {
            int count = 0;
            for (int i = 0; i < 8; i++)
            {
                if ((value & (1 << i)) != 0)
                    count++;
            }
            return count;
        }

        private static uint MixSeed(uint baseSeed, int salt)
        {
            uint z = baseSeed ^ ((uint)salt * 0x9E3779B9u);
            if (z == 0u)
                z = 0x6D2B79F5u;
            z ^= z >> 16;
            z *= 0x85EBCA6Bu;
            z ^= z >> 13;
            z *= 0xC2B2AE35u;
            z ^= z >> 16;
            return z == 0u ? 0xA511E9B3u : z;
        }
    }

    public readonly struct ForensicWallSplatterPlan
    {
        public readonly WallBloodArchetypeRow Row;
        public readonly int TileIndex;
        public readonly bool MirrorHorizontal;
        public readonly float DripMaxReach01;
        public readonly float VelocitySkew;
        public readonly float RollTiltDegrees;
        public readonly float ScaleMultiplier;
        public readonly float AspectRatioX;
        public readonly float DripDurationSeconds;
        public readonly float OrganicSeedOffset;
        public readonly int SatelliteMistCount;

        public ForensicWallSplatterPlan(
            WallBloodArchetypeRow row,
            int tileIndex,
            bool mirrorHorizontal,
            float dripMaxReach01,
            float velocitySkew,
            float rollTiltDegrees,
            float scaleMultiplier,
            float aspectRatioX,
            float dripDurationSeconds,
            float organicSeedOffset,
            int satelliteMistCount)
        {
            Row = row;
            TileIndex = tileIndex;
            MirrorHorizontal = mirrorHorizontal;
            DripMaxReach01 = dripMaxReach01;
            VelocitySkew = velocitySkew;
            RollTiltDegrees = rollTiltDegrees;
            ScaleMultiplier = scaleMultiplier;
            AspectRatioX = aspectRatioX;
            DripDurationSeconds = dripDurationSeconds;
            OrganicSeedOffset = organicSeedOffset;
            SatelliteMistCount = satelliteMistCount;
        }
    }

    public readonly struct ForensicFloorSplatterPlan
    {
        public readonly FloorBloodArchetypeRow Row;
        public readonly int TileIndex;
        public readonly bool MirrorHorizontal;
        public readonly float ScaleMultiplier;
        public readonly float AspectRatioX;
        public readonly float OrganicSeedOffset;

        public ForensicFloorSplatterPlan(
            FloorBloodArchetypeRow row,
            int tileIndex,
            bool mirrorHorizontal,
            float scaleMultiplier,
            float aspectRatioX,
            float organicSeedOffset)
        {
            Row = row;
            TileIndex = tileIndex;
            MirrorHorizontal = mirrorHorizontal;
            ScaleMultiplier = scaleMultiplier;
            AspectRatioX = aspectRatioX;
            OrganicSeedOffset = organicSeedOffset;
        }
    }

    /// <summary>
    /// Pure C# physics-driven blood classifier &amp; distribution solver.
    /// Translates impact speed, wound distance, lateral incidence, and event type into
    /// 4x4 forensic row selection, surface-tension drip limits, diagonal skew, and satellite misting.
    /// </summary>
    public static class ForensicBloodDistributionDomain
    {
        public static ForensicWallSplatterPlan ResolveWallSplatterPlan(
            float severity01,
            float impactSpeedMps,
            float distanceFromWoundM,
            float lateralDotRight,
            bool isCastOffArc,
            bool isShotgunOrExplosive,
            ref BloodTileShuffleBag shuffleBag,
            uint seed)
        {
            float sev = Clamp01(severity01);
            float speed = IsFinite(impactSpeedMps) && impactSpeedMps >= 0f ? impactSpeedMps : 4.5f;
            float dist = IsFinite(distanceFromWoundM) && distanceFromWoundM >= 0f ? distanceFromWoundM : 1.5f;
            float lateral = Clamp(lateralDotRight, -1.0f, 1.0f);

            uint h = seed == 0u ? 0x6D2B79F5u : seed;
            float u1 = NextFloat01(ref h);
            float u2 = NextFloat01(ref h);
            float u3 = NextFloat01(ref h);
            float u4 = NextFloat01(ref h);
            float u5 = NextFloat01(ref h);
            float u6 = NextFloat01(ref h);

            WallBloodArchetypeRow row;
            float dripMaxReach;

            if (isShotgunOrExplosive && sev >= 0.72f && dist <= 1.8f)
            {
                row = WallBloodArchetypeRow.HeavyViscousOoze;
                dripMaxReach = Lerp(0.70f, 1.00f, u1);
            }
            else if (isShotgunOrExplosive || (sev >= 0.60f && dist <= 2.4f))
            {
                row = WallBloodArchetypeRow.ObliqueSplashFan;
                dripMaxReach = Lerp(0.50f, 0.95f, u1);
            }
            else if (isCastOffArc)
            {
                row = WallBloodArchetypeRow.CastOffWhipArc;
                dripMaxReach = Lerp(0.20f, 0.58f, u1);
            }
            else
            {
                row = WallBloodArchetypeRow.FineMistRadial;
                dripMaxReach = (dist > 2.8f || sev < 0.35f) ? 0.0f : Lerp(0.0f, 0.24f, u1);
            }

            shuffleBag.NextVariant((int)row, seed, out int tileIndex, out bool mirrorHorizontal);

            float speedFactor = Clamp01(speed / 12.0f);
            float velocitySkew = Clamp(lateral * Lerp(0.25f, 0.55f, speedFactor), -0.55f, 0.55f);
            float rollJitter = (u2 * 2.0f - 1.0f) * 4.5f;
            float rollTiltDegrees = Clamp(-lateral * (isCastOffArc ? 14.0f : 7.0f) + rollJitter, -16.0f, 16.0f);
            float scaleMultiplier = Lerp(0.72f, 1.28f, u3);
            float aspectRatioX = Lerp(0.80f, 1.24f, u4);
            float dripDurationSeconds = Lerp(1.45f, 3.80f, u5);
            float organicSeedOffset = ((u6 * 991.0f) + (seed % 997u) * 0.37f) % 1000.0f;
            int satelliteMistCount = (sev >= 0.70f || isShotgunOrExplosive) ? 2 : (sev >= 0.42f ? 1 : 0);

            return new ForensicWallSplatterPlan(
                row,
                tileIndex,
                mirrorHorizontal,
                dripMaxReach,
                velocitySkew,
                rollTiltDegrees,
                scaleMultiplier,
                aspectRatioX,
                dripDurationSeconds,
                organicSeedOffset,
                satelliteMistCount);
        }

        public static ForensicFloorSplatterPlan ResolveFloorSplatterPlan(
            FloorBloodArchetypeRow row,
            ref BloodTileShuffleBag shuffleBag,
            uint seed)
        {
            uint h = seed == 0u ? 0x9E3779B9u : seed;
            float u1 = NextFloat01(ref h);
            float u2 = NextFloat01(ref h);
            float u3 = NextFloat01(ref h);

            shuffleBag.NextVariant((int)row, seed, out int tileIndex, out bool mirrorHorizontal);

            float scaleMultiplier = Lerp(0.82f, 1.22f, u1);
            float aspectRatioX = Lerp(0.86f, 1.18f, u2);
            float organicSeedOffset = ((u3 * 991.0f) + (seed % 997u) * 0.53f) % 1000.0f;

            return new ForensicFloorSplatterPlan(
                row,
                tileIndex,
                mirrorHorizontal,
                scaleMultiplier,
                aspectRatioX,
                organicSeedOffset);
        }

        private static float NextFloat01(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            if (state == 0u)
                state = 0x6D2B79F5u;
            return (state & 0xFFFFu) / 65535.0f;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float Clamp01(float v)
        {
            if (!IsFinite(v) || v <= 0f) return 0f;
            if (v >= 1f) return 1f;
            return v;
        }

        private static float Clamp(float v, float min, float max)
        {
            if (!IsFinite(v)) return 0f;
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    }
}
