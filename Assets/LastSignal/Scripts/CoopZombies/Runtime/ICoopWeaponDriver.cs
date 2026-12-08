using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopHitFeedbackTier : byte
    {
        None = 0,
        Body = 1,
        ArmorDeflect = 2,
        CriticalHead = 3,
        KillOrDismember = 4
    }

    public static class CoopHitFeedbackTierExtensions
    {
        public static HitFeedbackTier ToDomainTier(this CoopHitFeedbackTier tier)
        {
            switch (tier)
            {
                case CoopHitFeedbackTier.Body: return HitFeedbackTier.Body;
                case CoopHitFeedbackTier.ArmorDeflect: return HitFeedbackTier.ArmorDeflect;
                case CoopHitFeedbackTier.CriticalHead: return HitFeedbackTier.CriticalHead;
                case CoopHitFeedbackTier.KillOrDismember: return HitFeedbackTier.KillOrDismember;
                default: return HitFeedbackTier.None;
            }
        }

        public static CoopHitFeedbackTier FromDomainTier(HitFeedbackTier tier)
        {
            switch (tier)
            {
                case HitFeedbackTier.Body: return CoopHitFeedbackTier.Body;
                case HitFeedbackTier.ArmorDeflect: return CoopHitFeedbackTier.ArmorDeflect;
                case HitFeedbackTier.CriticalHead: return CoopHitFeedbackTier.CriticalHead;
                case HitFeedbackTier.KillOrDismember: return CoopHitFeedbackTier.KillOrDismember;
                default: return CoopHitFeedbackTier.None;
            }
        }
    }

    public readonly struct CoopWeaponShotResult
    {
        public readonly bool Fired;
        public readonly uint ShotId;
        public readonly Vector3 Origin;
        public readonly Vector3 Direction;
        public readonly CoopHitFeedbackTier HitTier;
        public readonly int HitZombieEntityId;
        public readonly HitZoneKind HitZone;
        public readonly Vector3 ImpactPoint;
        public readonly Vector3 ImpactNormal;
        public readonly bool HitEnvironment;
        public readonly float ShotRangeMeters;
        public readonly OverclockTier OverclockTier;
        public readonly WeaponId WeaponId;

        public CoopWeaponShotResult(
            bool fired, uint shotId, Vector3 origin, Vector3 direction,
            CoopHitFeedbackTier hitTier, int hitZombieEntityId)
        {
            Fired = fired;
            ShotId = shotId;
            Origin = origin;
            Direction = direction;
            HitTier = hitTier;
            HitZombieEntityId = hitZombieEntityId;
            HitZone = hitTier == CoopHitFeedbackTier.CriticalHead
                ? HitZoneKind.Head
                : (hitTier == CoopHitFeedbackTier.ArmorDeflect ? HitZoneKind.ArmorVest : HitZoneKind.Torso);
            ImpactPoint = default;
            ImpactNormal = Vector3.up;
            HitEnvironment = false;
            ShotRangeMeters = 0f;
            OverclockTier = OverclockTier.Tier0;
            WeaponId = default;
        }

        public CoopWeaponShotResult(
            bool fired,
            uint shotId,
            Vector3 origin,
            Vector3 direction,
            CoopHitFeedbackTier hitTier,
            int hitZombieEntityId,
            HitZoneKind hitZone,
            Vector3 impactPoint,
            Vector3 impactNormal,
            bool hitEnvironment,
            float shotRangeMeters,
            OverclockTier overclockTier,
            WeaponId weaponId)
        {
            Fired = fired;
            ShotId = shotId;
            Origin = origin;
            Direction = direction;
            HitTier = hitTier;
            HitZombieEntityId = hitZombieEntityId;
            HitZone = hitZone;
            ImpactPoint = impactPoint;
            ImpactNormal = impactNormal;
            HitEnvironment = hitEnvironment;
            ShotRangeMeters = shotRangeMeters;
            OverclockTier = overclockTier;
            WeaponId = weaponId;
        }
    }

    public interface ICoopWeaponDriver
    {
        WeaponId ActiveWeaponId { get; }
        bool IsReloading { get; }
        byte CurrentReloadStage { get; } // 0..4 (5-stage mechanical reload)
        void EquipWeapon(WeaponId weaponId, OverclockTier overclockTier, AmmoModType ammoMod, byte savedReloadStage);
        bool TryFire(uint shotId, Vector3 eyeOrigin, Vector3 eyeDirection, out CoopWeaponShotResult result);
        void BeginOrResumeReload(bool hasQuickHands);
        void InterruptReloadForAction();
        bool TryQuickMelee(Vector3 eyeOrigin, Vector3 eyeDirection, out int hitZombieEntityId);
    }

    public interface ICoopWeaponDriverBinder
    {
        void BindLoadout(
            CoopWeaponLoadout loadout,
            BalanceCatalog catalog,
            PlayerMatchLedger ledger = null,
            CoopPlayerController owner = null);
        void SetAiming(bool aiming);
    }

    public interface ICoopQuickMeleeDriver
    {
        Vector3 LastImpactPoint { get; }
        bool TryQuickMeleeStrike(
            Vector3 eyeOrigin,
            Vector3 eyeDirection,
            float rangeMeters,
            float coneMinDot,
            int damage,
            float staggerSeconds,
            out MeleeStrikeResult result);
    }

    public interface ICoopCombatFeedbackSink
    {
        void OnQuickMeleeSwing(Vector3 origin);
        void OnQuickMeleeImpact(Vector3 hitPoint, bool isKill, int shoveTargetCount);
        void OnQuickMeleeRejected(bool insufficientStamina);
    }

    public interface ICoopShotFeedbackSink
    {
        void OnWeaponFired(
            WeaponId weaponId,
            OverclockTier overclockTier,
            Vector3 muzzleOrigin,
            Vector3 shotDirection,
            Vector3 endPoint,
            Transform ejectionPort,
            uint shotId);

        void OnWeaponHitConfirmed(
            HitFeedbackTier tier,
            HitZoneKind zone,
            Vector3 hitPoint,
            Vector3 hitNormal,
            bool isEnvironment,
            int spDelta,
            OverclockTier overclockTier);

        void OnReloadStageEntered(WeaponId weaponId, MechanicalReloadStage stage, bool isEmptyReload);
        void OnWeaponDryFire(WeaponId weaponId);
        void OnWeaponEquipped(WeaponId weaponId);
    }

    public interface ICoopShotFeedbackRegistrar
    {
        void RegisterShotFeedbackSink(ICoopShotFeedbackSink sink);
        void UnregisterShotFeedbackSink(ICoopShotFeedbackSink sink);
    }

    public interface ICoopMaxAmmoResettable
    {
        void NotifyMaxAmmoGranted();
    }
}
