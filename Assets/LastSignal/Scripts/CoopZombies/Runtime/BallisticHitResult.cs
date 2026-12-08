using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public readonly struct BallisticHitResult
    {
        public readonly bool Hit;
        public readonly int ZombieEntityId;
        public readonly bool IsHeadshot;
        public readonly bool IsArmorDeflect;
        public readonly bool Killed;
        public readonly float DistanceMeters;
        public readonly bool IsPenetrated;
        public readonly Vector3 Point;
        public readonly Vector3 Normal;
        public readonly HitZoneKind HitZone;
        public readonly bool IsEnvironmentHit;
        public readonly bool Dismembered;
        public readonly bool HeadPopped;
        public readonly byte DismemberMask;
        public readonly bool ConvertedToCrawler;
        public readonly HitFeedbackTier HitTier;
        public readonly int SignalPointsDelta;
        public readonly int RewoundServerTick;
        public readonly bool WasRewindClamped;

        public BallisticHitResult(
            bool hit,
            int zombieEntityId,
            bool isHeadshot,
            bool isArmorDeflect,
            bool killed,
            float distanceMeters,
            bool isPenetrated,
            Vector3 point,
            Vector3 normal)
            : this(
                hit,
                zombieEntityId,
                isHeadshot,
                isArmorDeflect,
                killed,
                distanceMeters,
                isPenetrated,
                point,
                normal,
                isHeadshot ? HitZoneKind.Head : (isArmorDeflect ? HitZoneKind.ArmorVest : HitZoneKind.Torso),
                isEnvironmentHit: false,
                dismembered: false,
                headPopped: false)
        {
        }

        public BallisticHitResult(
            bool hit,
            int zombieEntityId,
            bool isHeadshot,
            bool isArmorDeflect,
            bool killed,
            float distanceMeters,
            bool isPenetrated,
            Vector3 point,
            Vector3 normal,
            HitZoneKind hitZone,
            bool isEnvironmentHit)
            : this(
                hit,
                zombieEntityId,
                isHeadshot,
                isArmorDeflect,
                killed,
                distanceMeters,
                isPenetrated,
                point,
                normal,
                hitZone,
                isEnvironmentHit,
                dismembered: false,
                headPopped: false)
        {
        }

        public BallisticHitResult(
            bool hit,
            int zombieEntityId,
            bool isHeadshot,
            bool isArmorDeflect,
            bool killed,
            float distanceMeters,
            bool isPenetrated,
            Vector3 point,
            Vector3 normal,
            HitZoneKind hitZone,
            bool isEnvironmentHit,
            bool dismembered,
            bool headPopped)
            : this(
                hit,
                zombieEntityId,
                isHeadshot,
                isArmorDeflect,
                killed,
                distanceMeters,
                isPenetrated,
                point,
                normal,
                hitZone,
                isEnvironmentHit,
                dismembered,
                headPopped,
                dismemberMask: 0,
                convertedToCrawler: false,
                hitTier: HitFeedbackTierResolver.Resolve(hit, killed || dismembered || headPopped, hitZone, isArmorDeflect),
                signalPointsDelta: 0,
                rewoundServerTick: 0,
                wasRewindClamped: false)
        {
        }

        public BallisticHitResult(
            bool hit,
            int zombieEntityId,
            bool isHeadshot,
            bool isArmorDeflect,
            bool killed,
            float distanceMeters,
            bool isPenetrated,
            Vector3 point,
            Vector3 normal,
            HitZoneKind hitZone,
            bool isEnvironmentHit,
            bool dismembered,
            bool headPopped,
            byte dismemberMask,
            bool convertedToCrawler,
            HitFeedbackTier hitTier,
            int signalPointsDelta,
            int rewoundServerTick,
            bool wasRewindClamped)
        {
            Hit = hit;
            ZombieEntityId = zombieEntityId;
            IsHeadshot = isHeadshot;
            IsArmorDeflect = isArmorDeflect;
            Killed = killed;
            DistanceMeters = distanceMeters;
            IsPenetrated = isPenetrated;
            Point = point;
            Normal = normal;
            HitZone = hitZone;
            IsEnvironmentHit = isEnvironmentHit;
            Dismembered = dismembered;
            HeadPopped = headPopped;
            DismemberMask = (byte)(dismemberMask & DismemberFlags.ValidMask);
            ConvertedToCrawler = convertedToCrawler;
            HitTier = hitTier;
            SignalPointsDelta = signalPointsDelta;
            RewoundServerTick = rewoundServerTick;
            WasRewindClamped = wasRewindClamped;
        }
    }
}
