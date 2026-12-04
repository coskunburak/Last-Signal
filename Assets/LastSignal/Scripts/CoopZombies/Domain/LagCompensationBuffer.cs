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

        public Vec3 Normalized()
        {
            float len = Length;
            return len > 1e-6f ? new Vec3(X / len, Y / len, Z / len) : new Vec3(0f, 0f, 1f);
        }

        public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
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
        public Vec3 BodyCenter { get; }
        public float BodyRadius { get; }
        public Vec3 HeadCenter { get; }
        public float HeadRadius { get; }

        public ZombieHitboxFrame(int entityId, Vec3 bodyCenter, float bodyRadius, Vec3 headCenter, float headRadius)
        {
            EntityId = entityId;
            BodyCenter = bodyCenter;
            BodyRadius = bodyRadius;
            HeadCenter = headCenter;
            HeadRadius = headRadius;
        }
    }

    public readonly struct LagCompHitResult
    {
        public bool Hit { get; }
        public int EntityId { get; }
        public bool IsHeadshot { get; }
        public float Distance { get; }
        public int RewoundServerTick { get; }

        public LagCompHitResult(bool hit, int entityId, bool isHeadshot, float distance, int rewoundServerTick)
        {
            Hit = hit;
            EntityId = entityId;
            IsHeadshot = isHeadshot;
            Distance = distance;
            RewoundServerTick = rewoundServerTick;
        }
    }

    /// <summary>
    /// Host lag-compensation ring buffer rewinding zombie hitboxes up to 200ms (LS-DOC-25).
    /// Zero UnityEngine dependencies; executes deterministically in EditMode and Host simulation.
    /// </summary>
    public sealed class LagCompensationBuffer
    {
        public const float MaxRewindSeconds = 0.200f;

        private readonly int _capacity;
        private readonly Dictionary<int, List<ZombieHitboxFrame>> _framesByTick =
            new Dictionary<int, List<ZombieHitboxFrame>>();
        private readonly Queue<int> _tickOrder = new Queue<int>();

        public LagCompensationBuffer(int capacityTicks = 16)
        {
            if (capacityTicks < 2) throw new ArgumentOutOfRangeException(nameof(capacityTicks));
            _capacity = capacityTicks;
        }

        public void RecordTick(int serverTick, IReadOnlyList<ZombieHitboxFrame> hitboxes)
        {
            if (hitboxes == null) throw new ArgumentNullException(nameof(hitboxes));

            if (!_framesByTick.TryGetValue(serverTick, out var list))
            {
                list = new List<ZombieHitboxFrame>(hitboxes.Count);
                _framesByTick[serverTick] = list;
                _tickOrder.Enqueue(serverTick);
            }
            else
            {
                list.Clear();
            }

            for (int i = 0; i < hitboxes.Count; i++)
                list.Add(hitboxes[i]);

            while (_tickOrder.Count > _capacity)
            {
                int oldTick = _tickOrder.Dequeue();
                _framesByTick.Remove(oldTick);
            }
        }

        public LagCompHitResult ValidateShot(
            int clientTick,
            int currentServerTick,
            float tickDeltaSeconds,
            Vec3 rayOrigin,
            Vec3 rayDir,
            float maxRange)
        {
            if (tickDeltaSeconds <= 0f) throw new ArgumentOutOfRangeException(nameof(tickDeltaSeconds));

            int maxRewindTicks = Math.Max(0, (int)Math.Floor(((double)MaxRewindSeconds / (double)tickDeltaSeconds) + 1e-6));
            int minAllowedTick = Math.Max(0, currentServerTick - maxRewindTicks);
            int targetTick = Math.Max(minAllowedTick, Math.Min(currentServerTick, clientTick));

            if (!_framesByTick.TryGetValue(targetTick, out var frames))
            {
                // Fallback to closest recorded tick >= minAllowedTick
                int bestTick = -1;
                foreach (int t in _tickOrder)
                {
                    if (t >= minAllowedTick && (bestTick < 0 || Math.Abs(t - targetTick) < Math.Abs(bestTick - targetTick)))
                        bestTick = t;
                }
                if (bestTick < 0 || !_framesByTick.TryGetValue(bestTick, out frames))
                    return new LagCompHitResult(false, 0, false, 0f, targetTick);
                targetTick = bestTick;
            }

            Vec3 dir = rayDir.Normalized();
            float closestDist = maxRange;
            int hitEntity = 0;
            bool hitHead = false;

            for (int i = 0; i < frames.Count; i++)
            {
                ZombieHitboxFrame f = frames[i];
                if (RayIntersectsSphere(rayOrigin, dir, f.HeadCenter, f.HeadRadius, out float headDist) && headDist < closestDist)
                {
                    closestDist = headDist;
                    hitEntity = f.EntityId;
                    hitHead = true;
                }
                else if (RayIntersectsSphere(rayOrigin, dir, f.BodyCenter, f.BodyRadius, out float bodyDist) && bodyDist < closestDist)
                {
                    closestDist = bodyDist;
                    hitEntity = f.EntityId;
                    hitHead = false;
                }
            }

            return new LagCompHitResult(hitEntity != 0, hitEntity, hitHead, hitEntity != 0 ? closestDist : 0f, targetTick);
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
