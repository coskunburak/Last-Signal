using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct Vec3 : IEquatable<Vec3>
    {
        public float X { get; }
        public float Y { get; }
        public float Z { get; }

        public Vec3(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }

        public float LengthSq => X * X + Y * Y + Z * Z;
        public float Length => (float)Math.Sqrt(LengthSq);
        public bool IsFinite =>
            !float.IsNaN(X) && !float.IsInfinity(X) &&
            !float.IsNaN(Y) && !float.IsInfinity(Y) &&
            !float.IsNaN(Z) && !float.IsInfinity(Z);

        public Vec3 Normalized()
        {
            float len = Length;
            return len > 1e-6f ? new Vec3(X / len, Y / len, Z / len) : new Vec3(0f, 0f, 1f);
        }

        public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        public static Vec3 Lerp(Vec3 a, Vec3 b, float t)
        {
            float clamped = t < 0f ? 0f : (t > 1f ? 1f : t);
            return new Vec3(
                a.X + (b.X - a.X) * clamped,
                a.Y + (b.Y - a.Y) * clamped,
                a.Z + (b.Z - a.Z) * clamped);
        }

        public static Vec3 RotateY(Vec3 local, float yawDeg)
        {
            if (Math.Abs(yawDeg) < 1e-4f || float.IsNaN(yawDeg) || float.IsInfinity(yawDeg))
                return local;

            double rad = yawDeg * (Math.PI / 180.0);
            float cos = (float)Math.Cos(rad);
            float sin = (float)Math.Sin(rad);
            return new Vec3(
                local.X * cos + local.Z * sin,
                local.Y,
                -local.X * sin + local.Z * cos);
        }

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, float s) => new Vec3(a.X * s, a.Y * s, a.Z * s);

        public bool Equals(Vec3 other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object obj) => obj is Vec3 other && Equals(other);
        public override int GetHashCode() => unchecked((X.GetHashCode() * 397) ^ (Y.GetHashCode() * 17) ^ Z.GetHashCode());
    }

    public readonly struct ZombieHitboxFrame
    {
        public int EntityId { get; }
        public ZombieArchetype Archetype { get; }
        public bool IsCrawler { get; }
        public byte DismemberMask { get; }
        public bool HasAnatomicalLimbs { get; }
        public bool HasBossNodule { get; }

        public Vec3 BodyCenter { get; }
        public float BodyRadius { get; }
        public Vec3 HeadCenter { get; }
        public float HeadRadius { get; }
        public Vec3 LeftArmCenter { get; }
        public Vec3 RightArmCenter { get; }
        public float ArmRadius { get; }
        public Vec3 LeftLegCenter { get; }
        public Vec3 RightLegCenter { get; }
        public float LegRadius { get; }
        public Vec3 BossNoduleCenter { get; }
        public float BossNoduleRadius { get; }

        public ZombieHitboxFrame(int entityId, Vec3 bodyCenter, float bodyRadius, Vec3 headCenter, float headRadius)
        {
            EntityId = entityId;
            Archetype = ZombieArchetype.Shambler;
            IsCrawler = false;
            DismemberMask = DismemberFlags.None;
            HasAnatomicalLimbs = false;
            HasBossNodule = false;
            BodyCenter = bodyCenter;
            BodyRadius = bodyRadius;
            HeadCenter = headCenter;
            HeadRadius = headRadius;
            LeftArmCenter = default;
            RightArmCenter = default;
            ArmRadius = 0f;
            LeftLegCenter = default;
            RightLegCenter = default;
            LegRadius = 0f;
            BossNoduleCenter = default;
            BossNoduleRadius = 0f;
        }

        public ZombieHitboxFrame(
            int entityId,
            ZombieArchetype archetype,
            bool isCrawler,
            byte dismemberMask,
            Vec3 bodyCenter,
            float bodyRadius,
            Vec3 headCenter,
            float headRadius,
            Vec3 leftArmCenter,
            Vec3 rightArmCenter,
            float armRadius,
            Vec3 leftLegCenter,
            Vec3 rightLegCenter,
            float legRadius,
            bool hasBossNodule = false,
            Vec3 bossNoduleCenter = default,
            float bossNoduleRadius = 0f)
        {
            EntityId = entityId;
            Archetype = archetype;
            IsCrawler = isCrawler;
            DismemberMask = (byte)(dismemberMask & DismemberFlags.ValidMask);
            HasAnatomicalLimbs = true;
            HasBossNodule = hasBossNodule;
            BodyCenter = bodyCenter;
            BodyRadius = bodyRadius;
            HeadCenter = headCenter;
            HeadRadius = headRadius;
            LeftArmCenter = leftArmCenter;
            RightArmCenter = rightArmCenter;
            ArmRadius = armRadius;
            LeftLegCenter = leftLegCenter;
            RightLegCenter = rightLegCenter;
            LegRadius = legRadius;
            BossNoduleCenter = bossNoduleCenter;
            BossNoduleRadius = bossNoduleRadius;
        }

        public static ZombieHitboxFrame CreateFromTransform(
            int entityId,
            ZombieArchetype archetype,
            Vec3 rootPosition,
            float yawDeg,
            bool isCrawler,
            byte dismemberMask)
        {
            float scale = archetype == ZombieArchetype.SignalHusk ? 1.35f :
                          archetype == ZombieArchetype.ArmoredRiot ? 1.12f : 1.0f;

            Vec3 localHead = isCrawler
                ? new Vec3(0f, 0.42f, 0.35f)
                : new Vec3(0f, 1.62f * scale, 0f);
            Vec3 localBody = isCrawler
                ? new Vec3(0f, 0.32f, 0f)
                : new Vec3(0f, 0.96f * scale, 0f);
            Vec3 localLArm = isCrawler
                ? new Vec3(-0.42f * scale, 0.34f, 0.18f)
                : new Vec3(-0.42f * scale, 0.96f * scale, 0f);
            Vec3 localRArm = isCrawler
                ? new Vec3(0.42f * scale, 0.34f, 0.18f)
                : new Vec3(0.42f * scale, 0.96f * scale, 0f);
            Vec3 localLLeg = isCrawler
                ? new Vec3(-0.17f * scale, 0.24f, -0.25f)
                : new Vec3(-0.17f * scale, 0.34f * scale, 0f);
            Vec3 localRLeg = isCrawler
                ? new Vec3(0.17f * scale, 0.24f, -0.25f)
                : new Vec3(0.17f * scale, 0.34f * scale, 0f);

            bool hasNodule = archetype == ZombieArchetype.SignalHusk;
            Vec3 localNodule = isCrawler
                ? new Vec3(0f, 0.45f, -0.35f)
                : new Vec3(0f, 1.45f, -0.35f);

            return new ZombieHitboxFrame(
                entityId,
                archetype,
                isCrawler,
                dismemberMask,
                bodyCenter: rootPosition + Vec3.RotateY(localBody, yawDeg),
                bodyRadius: (isCrawler ? 0.36f : 0.38f) * scale,
                headCenter: rootPosition + Vec3.RotateY(localHead, yawDeg),
                headRadius: 0.24f * scale,
                leftArmCenter: rootPosition + Vec3.RotateY(localLArm, yawDeg),
                rightArmCenter: rootPosition + Vec3.RotateY(localRArm, yawDeg),
                armRadius: 0.18f * scale,
                leftLegCenter: rootPosition + Vec3.RotateY(localLLeg, yawDeg),
                rightLegCenter: rootPosition + Vec3.RotateY(localRLeg, yawDeg),
                legRadius: (isCrawler ? 0.18f : 0.20f) * scale,
                hasBossNodule: hasNodule,
                bossNoduleCenter: hasNodule ? rootPosition + Vec3.RotateY(localNodule, yawDeg) : default,
                bossNoduleRadius: hasNodule ? 0.24f : 0f);
        }

        public static ZombieHitboxFrame Lerp(in ZombieHitboxFrame a, in ZombieHitboxFrame b, float alpha)
        {
            float t = alpha < 0f ? 0f : (alpha > 1f ? 1f : alpha);
            bool useBState = t >= 0.5f;
            bool hasLimbs = a.HasAnatomicalLimbs || b.HasAnatomicalLimbs;

            Vec3 bodyCenter = Vec3.Lerp(a.BodyCenter, b.BodyCenter, t);
            float bodyRadius = a.BodyRadius + (b.BodyRadius - a.BodyRadius) * t;
            Vec3 headCenter = Vec3.Lerp(a.HeadCenter, b.HeadCenter, t);
            float headRadius = a.HeadRadius + (b.HeadRadius - a.HeadRadius) * t;

            if (!hasLimbs)
                return new ZombieHitboxFrame(a.EntityId, bodyCenter, bodyRadius, headCenter, headRadius);

            return new ZombieHitboxFrame(
                a.EntityId,
                useBState ? b.Archetype : a.Archetype,
                useBState ? b.IsCrawler : a.IsCrawler,
                useBState ? b.DismemberMask : a.DismemberMask,
                bodyCenter,
                bodyRadius,
                headCenter,
                headRadius,
                Vec3.Lerp(a.LeftArmCenter, b.LeftArmCenter, t),
                Vec3.Lerp(a.RightArmCenter, b.RightArmCenter, t),
                a.ArmRadius + (b.ArmRadius - a.ArmRadius) * t,
                Vec3.Lerp(a.LeftLegCenter, b.LeftLegCenter, t),
                Vec3.Lerp(a.RightLegCenter, b.RightLegCenter, t),
                a.LegRadius + (b.LegRadius - a.LegRadius) * t,
                a.HasBossNodule || b.HasBossNodule,
                Vec3.Lerp(a.BossNoduleCenter, b.BossNoduleCenter, t),
                a.BossNoduleRadius + (b.BossNoduleRadius - a.BossNoduleRadius) * t);
        }
    }

    public readonly struct LagCompRewindWindow
    {
        public float RawRewindSeconds { get; }
        public float ClampedRewindSeconds { get; }
        public bool WasClamped { get; }
        public double TargetServerTickExact { get; }
        public int TickA { get; }
        public int TickB { get; }
        public float Alpha { get; }

        public LagCompRewindWindow(
            float rawRewindSeconds,
            float clampedRewindSeconds,
            bool wasClamped,
            double targetServerTickExact,
            int tickA,
            int tickB,
            float alpha)
        {
            RawRewindSeconds = rawRewindSeconds;
            ClampedRewindSeconds = clampedRewindSeconds;
            WasClamped = wasClamped;
            TargetServerTickExact = targetServerTickExact;
            TickA = tickA;
            TickB = tickB;
            Alpha = alpha;
        }
    }

    public readonly struct LagCompHitResult
    {
        public bool Hit { get; }
        public int EntityId { get; }
        public bool IsHeadshot { get; }
        public float Distance { get; }
        public int RewoundServerTick { get; }
        public HitZoneKind HitZone { get; }
        public Vec3 HitPoint { get; }
        public Vec3 HitNormal { get; }
        public float RewindSeconds { get; }
        public bool WasClamped { get; }
        public float InterpolationAlpha { get; }
        public int InterpolatedTickA { get; }
        public int InterpolatedTickB { get; }

        public LagCompHitResult(bool hit, int entityId, bool isHeadshot, float distance, int rewoundServerTick)
            : this(
                hit,
                entityId,
                isHeadshot,
                distance,
                rewoundServerTick,
                isHeadshot ? HitZoneKind.Head : HitZoneKind.Torso,
                default,
                new Vec3(0f, 0f, -1f),
                0f,
                false,
                0f,
                rewoundServerTick,
                rewoundServerTick)
        {
        }

        public LagCompHitResult(
            bool hit,
            int entityId,
            bool isHeadshot,
            float distance,
            int rewoundServerTick,
            HitZoneKind hitZone,
            Vec3 hitPoint,
            Vec3 hitNormal,
            float rewindSeconds,
            bool wasClamped,
            float interpolationAlpha,
            int interpolatedTickA,
            int interpolatedTickB)
        {
            Hit = hit;
            EntityId = entityId;
            IsHeadshot = isHeadshot;
            Distance = distance;
            RewoundServerTick = rewoundServerTick;
            HitZone = hitZone;
            HitPoint = hitPoint;
            HitNormal = hitNormal;
            RewindSeconds = rewindSeconds;
            WasClamped = wasClamped;
            InterpolationAlpha = interpolationAlpha;
            InterpolatedTickA = interpolatedTickA;
            InterpolatedTickB = interpolatedTickB;
        }
    }

    /// <summary>
    /// Host lag-compensation ring buffer rewinding zombie standing/crawler anatomical hitboxes up to 200ms (LS-DOC-25).
    /// Zero UnityEngine dependencies; zero steady-state GC allocations.
    /// </summary>
    public sealed class LagCompensationBuffer
    {
        public const float MaxRewindSeconds = 0.200f;
        public const int DefaultCapacityTicks = 16;
        public const int MaxZombiesPerTick = CoopSnapshotCodec.MaxZombies;

        private const float HeadPreferenceMarginMeters = 0.15f;

        private readonly int _capacity;
        private readonly int _maxZombiesPerTick;
        private readonly bool[] _slotOccupied;
        private readonly int[] _slotTicks;
        private readonly int[] _slotCounts;
        private readonly ZombieHitboxFrame[] _frames;

        private int _writeCursor;

        public int CapacityTicks => _capacity;
        public int MaxZombiesPerSlot => _maxZombiesPerTick;
        public int RecordedTickCount { get; private set; }
        public int LatestRecordedTick { get; private set; }

        public LagCompensationBuffer(int capacityTicks = DefaultCapacityTicks, int maxZombiesPerTick = MaxZombiesPerTick)
        {
            if (capacityTicks < 2) throw new ArgumentOutOfRangeException(nameof(capacityTicks));
            if (maxZombiesPerTick < 1) throw new ArgumentOutOfRangeException(nameof(maxZombiesPerTick));

            _capacity = capacityTicks;
            _maxZombiesPerTick = maxZombiesPerTick;
            _slotOccupied = new bool[_capacity];
            _slotTicks = new int[_capacity];
            _slotCounts = new int[_capacity];
            _frames = new ZombieHitboxFrame[_capacity * _maxZombiesPerTick];
        }

        public void Clear()
        {
            Array.Clear(_slotOccupied, 0, _capacity);
            Array.Clear(_slotTicks, 0, _capacity);
            Array.Clear(_slotCounts, 0, _capacity);
            _writeCursor = 0;
            RecordedTickCount = 0;
            LatestRecordedTick = 0;
        }

        public void RecordTick(int serverTick, ZombieHitboxFrame[] hitboxes)
        {
            if (hitboxes == null) throw new ArgumentNullException(nameof(hitboxes));
            RecordTick(serverTick, new ReadOnlySpan<ZombieHitboxFrame>(hitboxes));
        }

        public void RecordTick(int serverTick, IReadOnlyList<ZombieHitboxFrame> hitboxes)
        {
            if (hitboxes == null) throw new ArgumentNullException(nameof(hitboxes));

            int slot = AcquireSlotForTick(serverTick);
            int count = Math.Min(hitboxes.Count, _maxZombiesPerTick);
            int baseOffset = slot * _maxZombiesPerTick;
            for (int i = 0; i < count; i++)
                _frames[baseOffset + i] = hitboxes[i];

            _slotCounts[slot] = count;
            if (RecordedTickCount == 1 || serverTick > LatestRecordedTick)
                LatestRecordedTick = serverTick;
        }

        public void RecordTick(int serverTick, ReadOnlySpan<ZombieHitboxFrame> hitboxes)
        {
            int slot = AcquireSlotForTick(serverTick);
            int count = Math.Min(hitboxes.Length, _maxZombiesPerTick);
            int baseOffset = slot * _maxZombiesPerTick;
            for (int i = 0; i < count; i++)
                _frames[baseOffset + i] = hitboxes[i];

            _slotCounts[slot] = count;
            if (RecordedTickCount == 1 || serverTick > LatestRecordedTick)
                LatestRecordedTick = serverTick;
        }

        public bool TryGetTickCount(int serverTick, out int zombieCount)
        {
            int slot = FindSlotForTick(serverTick);
            if (slot < 0)
            {
                zombieCount = 0;
                return false;
            }

            zombieCount = _slotCounts[slot];
            return true;
        }

        public bool TryGetInterpolatedFrame(int entityId, int tickA, int tickB, float alpha, out ZombieHitboxFrame interpolated)
        {
            int slotB = FindSlotForTick(tickB);
            if (slotB < 0)
            {
                interpolated = default;
                return false;
            }

            if (!TryFindEntityInSlot(slotB, entityId, out ZombieHitboxFrame frameB))
            {
                interpolated = default;
                return false;
            }

            if (tickA == tickB)
            {
                interpolated = frameB;
                return true;
            }

            int slotA = FindSlotForTick(tickA);
            if (slotA < 0 || !TryFindEntityInSlot(slotA, entityId, out ZombieHitboxFrame frameA))
            {
                interpolated = frameB;
                return true;
            }

            interpolated = ZombieHitboxFrame.Lerp(in frameA, in frameB, alpha);
            return true;
        }

        public static LagCompRewindWindow ComputeRewindWindow(
            int currentServerTick,
            int clientTick,
            float clientRttMs,
            float tickDeltaSeconds,
            float subTickAlpha = 0f)
        {
            if (tickDeltaSeconds <= 0f || float.IsNaN(tickDeltaSeconds) || float.IsInfinity(tickDeltaSeconds))
                throw new ArgumentOutOfRangeException(nameof(tickDeltaSeconds));

            float safeAlpha = (float.IsNaN(subTickAlpha) || float.IsInfinity(subTickAlpha))
                ? 0f
                : Math.Max(0f, Math.Min(1f, subTickAlpha));

            float safeRttMs = (float.IsNaN(clientRttMs) || float.IsInfinity(clientRttMs) || clientRttMs <= 0f)
                ? 0f
                : clientRttMs;

            double rawRewindSec;
            if (clientTick > 0 && clientTick < currentServerTick)
            {
                double exactClientTick = clientTick + safeAlpha;
                rawRewindSec = Math.Max(0.0, (currentServerTick - exactClientTick) * (double)tickDeltaSeconds);
            }
            else
            {
                rawRewindSec = Math.Max(0.0, safeRttMs * 0.001);
            }

            bool wasClamped = rawRewindSec > (double)MaxRewindSeconds + 1e-6;
            double clampedRewindSec = Math.Min((double)MaxRewindSeconds, rawRewindSec);
            double maxRewindTicksExact = ((double)MaxRewindSeconds / (double)tickDeltaSeconds) + 1e-6;
            double rewindTicksExact = Math.Min(maxRewindTicksExact, clampedRewindSec / (double)tickDeltaSeconds);
            double targetExact = Math.Max(0.0, currentServerTick - rewindTicksExact);

            double rounded = Math.Round(targetExact);
            int tickA;
            int tickB;
            float alpha;
            if (Math.Abs(targetExact - rounded) < 1e-5)
            {
                int snapped = (int)rounded;
                tickA = snapped;
                tickB = snapped;
                alpha = 0f;
                targetExact = snapped;
            }
            else
            {
                tickA = (int)Math.Floor(targetExact);
                tickB = (int)Math.Ceiling(targetExact);
                alpha = (float)Math.Max(0.0, Math.Min(1.0, targetExact - tickA));
            }

            return new LagCompRewindWindow(
                (float)rawRewindSec,
                (float)clampedRewindSec,
                wasClamped,
                targetExact,
                tickA,
                tickB,
                alpha);
        }

        public LagCompHitResult ValidateShot(
            int clientTick,
            int currentServerTick,
            float tickDeltaSeconds,
            Vec3 rayOrigin,
            Vec3 rayDir,
            float maxRange)
        {
            if (tickDeltaSeconds <= 0f || float.IsNaN(tickDeltaSeconds) || float.IsInfinity(tickDeltaSeconds))
                throw new ArgumentOutOfRangeException(nameof(tickDeltaSeconds));

            if (!rayOrigin.IsFinite || !rayDir.IsFinite || rayDir.LengthSq <= 1e-8f || maxRange <= 0f)
                return new LagCompHitResult(false, 0, false, 0f, Math.Max(0, currentServerTick));

            int maxRewindTicks = Math.Max(0, (int)Math.Floor(((double)MaxRewindSeconds / (double)tickDeltaSeconds) + 1e-6));
            int minAllowedTick = Math.Max(0, currentServerTick - maxRewindTicks);
            int targetTick = Math.Max(minAllowedTick, Math.Min(currentServerTick, clientTick));

            int slot = FindSlotForTick(targetTick);
            if (slot < 0)
            {
                int bestSlot = FindClosestSlotAtOrAfter(minAllowedTick, targetTick);
                if (bestSlot < 0)
                    return new LagCompHitResult(false, 0, false, 0f, targetTick);

                slot = bestSlot;
                targetTick = _slotTicks[slot];
            }

            Vec3 dir = rayDir.Normalized();
            float closestDist = maxRange;
            int hitEntity = 0;
            bool hitHead = false;
            HitZoneKind hitZone = HitZoneKind.Torso;
            Vec3 hitPoint = default;
            Vec3 hitNormal = new Vec3(0f, 0f, -1f);

            int count = _slotCounts[slot];
            int baseOffset = slot * _maxZombiesPerTick;
            for (int i = 0; i < count; i++)
            {
                ZombieHitboxFrame f = _frames[baseOffset + i];
                if (EvaluateFrameIntersection(
                    in f,
                    rayOrigin,
                    dir,
                    closestDist,
                    out float dist,
                    out HitZoneKind zone,
                    out Vec3 sphereCenter))
                {
                    closestDist = dist;
                    hitEntity = f.EntityId;
                    hitZone = zone;
                    hitHead = zone == HitZoneKind.Head || zone == HitZoneKind.BossNodule;
                    hitPoint = rayOrigin + dir * dist;
                    hitNormal = (hitPoint - sphereCenter).Normalized();
                }
            }

            float rewindSec = Math.Max(0f, (currentServerTick - targetTick) * tickDeltaSeconds);
            bool wasClamped = clientTick < minAllowedTick;

            return new LagCompHitResult(
                hitEntity != 0,
                hitEntity,
                hitHead,
                hitEntity != 0 ? closestDist : 0f,
                targetTick,
                hitZone,
                hitPoint,
                hitNormal,
                rewindSec,
                wasClamped,
                0f,
                targetTick,
                targetTick);
        }

        public LagCompHitResult ValidateShotInterpolated(
            int clientTick,
            int currentServerTick,
            float clientRttMs,
            float tickDeltaSeconds,
            Vec3 rayOrigin,
            Vec3 rayDir,
            float maxRange,
            float subTickAlpha = 0f,
            ReadOnlySpan<int> ignoreEntityIds = default)
        {
            if (tickDeltaSeconds <= 0f || float.IsNaN(tickDeltaSeconds) || float.IsInfinity(tickDeltaSeconds))
                throw new ArgumentOutOfRangeException(nameof(tickDeltaSeconds));

            LagCompRewindWindow window = ComputeRewindWindow(
                currentServerTick,
                clientTick,
                clientRttMs,
                tickDeltaSeconds,
                subTickAlpha);

            int reprTick = (int)Math.Round(window.TargetServerTickExact);

            if (!rayOrigin.IsFinite || !rayDir.IsFinite || rayDir.LengthSq <= 1e-8f || maxRange <= 0f || float.IsNaN(maxRange))
            {
                return new LagCompHitResult(
                    false, 0, false, 0f, reprTick, HitZoneKind.Torso,
                    default, new Vec3(0f, 0f, -1f),
                    window.ClampedRewindSeconds, window.WasClamped,
                    window.Alpha, window.TickA, window.TickB);
            }

            int maxRewindTicks = Math.Max(0, (int)Math.Floor(((double)MaxRewindSeconds / (double)tickDeltaSeconds) + 1e-6));
            int minAllowedTick = Math.Max(0, currentServerTick - maxRewindTicks);

            int slotA = FindSlotForTick(window.TickA);
            int slotB = window.TickB == window.TickA ? slotA : FindSlotForTick(window.TickB);

            if (slotA < 0 && slotB < 0)
            {
                int fallbackSlot = FindClosestSlotAtOrAfter(minAllowedTick, reprTick);
                if (fallbackSlot < 0)
                {
                    return new LagCompHitResult(
                        false, 0, false, 0f, reprTick, HitZoneKind.Torso,
                        default, new Vec3(0f, 0f, -1f),
                        window.ClampedRewindSeconds, window.WasClamped,
                        window.Alpha, window.TickA, window.TickB);
                }
                slotA = fallbackSlot;
                slotB = fallbackSlot;
                reprTick = _slotTicks[fallbackSlot];
            }
            else if (slotB < 0)
            {
                slotB = slotA;
                reprTick = _slotTicks[slotA];
            }
            else if (slotA < 0)
            {
                slotA = slotB;
                reprTick = _slotTicks[slotB];
            }

            Vec3 dir = rayDir.Normalized();
            float closestDist = maxRange;
            int hitEntity = 0;
            bool hitHead = false;
            HitZoneKind hitZone = HitZoneKind.Torso;
            Vec3 hitPoint = default;
            Vec3 hitNormal = new Vec3(0f, 0f, -1f);

            int countB = _slotCounts[slotB];
            int baseB = slotB * _maxZombiesPerTick;
            bool doLerp = slotA != slotB && window.Alpha > 1e-5f;

            for (int i = 0; i < countB; i++)
            {
                ZombieHitboxFrame frameB = _frames[baseB + i];
                if (ContainsEntityId(ignoreEntityIds, frameB.EntityId))
                    continue;

                ZombieHitboxFrame evalFrame = frameB;
                if (doLerp && TryFindEntityInSlot(slotA, frameB.EntityId, out ZombieHitboxFrame frameA))
                    evalFrame = ZombieHitboxFrame.Lerp(in frameA, in frameB, window.Alpha);

                if (EvaluateFrameIntersection(
                    in evalFrame,
                    rayOrigin,
                    dir,
                    closestDist,
                    out float dist,
                    out HitZoneKind zone,
                    out Vec3 sphereCenter))
                {
                    closestDist = dist;
                    hitEntity = evalFrame.EntityId;
                    hitZone = zone;
                    hitHead = zone == HitZoneKind.Head || zone == HitZoneKind.BossNodule;
                    hitPoint = rayOrigin + dir * dist;
                    hitNormal = (hitPoint - sphereCenter).Normalized();
                }
            }

            return new LagCompHitResult(
                hitEntity != 0,
                hitEntity,
                hitHead,
                hitEntity != 0 ? closestDist : 0f,
                reprTick,
                hitZone,
                hitPoint,
                hitNormal,
                window.ClampedRewindSeconds,
                window.WasClamped,
                doLerp ? window.Alpha : 0f,
                _slotTicks[slotA],
                _slotTicks[slotB]);
        }

        private int AcquireSlotForTick(int serverTick)
        {
            int existing = FindSlotForTick(serverTick);
            if (existing >= 0)
                return existing;

            int slot = _writeCursor;
            _writeCursor = (_writeCursor + 1) % _capacity;

            if (!_slotOccupied[slot])
            {
                _slotOccupied[slot] = true;
                RecordedTickCount++;
            }

            _slotTicks[slot] = serverTick;
            _slotCounts[slot] = 0;
            return slot;
        }

        private int FindSlotForTick(int serverTick)
        {
            for (int i = 0; i < _capacity; i++)
            {
                if (_slotOccupied[i] && _slotTicks[i] == serverTick)
                    return i;
            }
            return -1;
        }

        private int FindClosestSlotAtOrAfter(int minAllowedTick, int targetTick)
        {
            int bestSlot = -1;
            int bestDelta = int.MaxValue;
            for (int i = 0; i < _capacity; i++)
            {
                if (!_slotOccupied[i])
                    continue;

                int tick = _slotTicks[i];
                if (tick < minAllowedTick)
                    continue;

                int delta = Math.Abs(tick - targetTick);
                if (bestSlot < 0 || delta < bestDelta)
                {
                    bestSlot = i;
                    bestDelta = delta;
                }
            }
            return bestSlot;
        }

        private bool TryFindEntityInSlot(int slot, int entityId, out ZombieHitboxFrame frame)
        {
            int count = _slotCounts[slot];
            int baseOffset = slot * _maxZombiesPerTick;
            for (int i = 0; i < count; i++)
            {
                if (_frames[baseOffset + i].EntityId == entityId)
                {
                    frame = _frames[baseOffset + i];
                    return true;
                }
            }

            frame = default;
            return false;
        }

        private static bool ContainsEntityId(ReadOnlySpan<int> entityIds, int targetId)
        {
            for (int i = 0; i < entityIds.Length; i++)
            {
                if (entityIds[i] == targetId)
                    return true;
            }
            return false;
        }

        private static bool EvaluateFrameIntersection(
            in ZombieHitboxFrame f,
            Vec3 origin,
            Vec3 dir,
            float maxDist,
            out float bestDist,
            out HitZoneKind bestZone,
            out Vec3 bestCenter)
        {
            bestDist = maxDist;
            bestZone = HitZoneKind.Torso;
            bestCenter = default;
            bool anyHit = false;

            float headDist = float.MaxValue;
            bool hitHead = false;
            Vec3 headCenter = f.HeadCenter;
            if (!DismemberFlags.HasHead(f.DismemberMask) &&
                f.HeadRadius > 0f &&
                RayIntersectsSphere(origin, dir, headCenter, f.HeadRadius, out float hd) &&
                hd <= maxDist)
            {
                headDist = hd;
                hitHead = true;
                bestDist = hd;
                bestZone = HitZoneKind.Head;
                bestCenter = headCenter;
                anyHit = true;
            }

            if (f.HasBossNodule &&
                f.BossNoduleRadius > 0f &&
                RayIntersectsSphere(origin, dir, f.BossNoduleCenter, f.BossNoduleRadius, out float nd) &&
                nd <= maxDist &&
                (!anyHit || nd <= bestDist + HeadPreferenceMarginMeters))
            {
                bestDist = nd;
                bestZone = HitZoneKind.BossNodule;
                bestCenter = f.BossNoduleCenter;
                anyHit = true;
            }

            if (f.BodyRadius > 0f &&
                RayIntersectsSphere(origin, dir, f.BodyCenter, f.BodyRadius, out float bd) &&
                bd <= maxDist)
            {
                // Preserve head priority when ray grazes both head and torso within tight margin.
                bool preferHead = hitHead && headDist <= bd + HeadPreferenceMarginMeters;
                if (!preferHead && (!anyHit || bd < bestDist))
                {
                    bestDist = bd;
                    bestZone = f.Archetype == ZombieArchetype.ArmoredRiot
                        ? HitZoneKind.ArmorVest
                        : HitZoneKind.Torso;
                    bestCenter = f.BodyCenter;
                    anyHit = true;
                }
            }

            if (f.HasAnatomicalLimbs)
            {
                if (!DismemberFlags.HasFlag(f.DismemberMask, DismemberFlags.LArm) &&
                    f.ArmRadius > 0f &&
                    RayIntersectsSphere(origin, dir, f.LeftArmCenter, f.ArmRadius, out float lad) &&
                    lad <= maxDist &&
                    (!anyHit || lad < bestDist))
                {
                    bestDist = lad;
                    bestZone = HitZoneKind.LeftArm;
                    bestCenter = f.LeftArmCenter;
                    anyHit = true;
                }

                if (!DismemberFlags.HasFlag(f.DismemberMask, DismemberFlags.RArm) &&
                    f.ArmRadius > 0f &&
                    RayIntersectsSphere(origin, dir, f.RightArmCenter, f.ArmRadius, out float rad) &&
                    rad <= maxDist &&
                    (!anyHit || rad < bestDist))
                {
                    bestDist = rad;
                    bestZone = HitZoneKind.RightArm;
                    bestCenter = f.RightArmCenter;
                    anyHit = true;
                }

                if (!DismemberFlags.HasFlag(f.DismemberMask, DismemberFlags.LLeg) &&
                    f.LegRadius > 0f &&
                    RayIntersectsSphere(origin, dir, f.LeftLegCenter, f.LegRadius, out float lld) &&
                    lld <= maxDist &&
                    (!anyHit || lld < bestDist))
                {
                    bestDist = lld;
                    bestZone = HitZoneKind.LeftLeg;
                    bestCenter = f.LeftLegCenter;
                    anyHit = true;
                }

                if (!DismemberFlags.HasFlag(f.DismemberMask, DismemberFlags.RLeg) &&
                    f.LegRadius > 0f &&
                    RayIntersectsSphere(origin, dir, f.RightLegCenter, f.LegRadius, out float rld) &&
                    rld <= maxDist &&
                    (!anyHit || rld < bestDist))
                {
                    bestDist = rld;
                    bestZone = HitZoneKind.RightLeg;
                    bestCenter = f.RightLegCenter;
                    anyHit = true;
                }
            }

            return anyHit;
        }

        private static bool RayIntersectsSphere(Vec3 origin, Vec3 dirNormalized, Vec3 center, float radius, out float hitDist)
        {
            hitDist = 0f;
            Vec3 oc = origin - center;
            float b = Vec3.Dot(oc, dirNormalized);
            float c = Vec3.Dot(oc, oc) - radius * radius;
            float discriminant = b * b - c;
            if (discriminant < 0f) return false;

            float sqrtD = (float)Math.Sqrt(discriminant);
            float t = -b - sqrtD;
            if (t < 0f) t = -b + sqrtD;
            if (t < 0f) return false;

            hitDist = t;
            return true;
        }
    }
}
