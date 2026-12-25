using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct WeaponResponsivenessSpec
    {
        public readonly string WeaponClassId;
        public readonly float SprintToFireSeconds;
        public readonly float AdsFromSprintSeconds;
        public readonly float ReloadCancelThreshold01;
        public readonly float FireBufferWindowSeconds;
        public readonly float MeleeBufferWindowSeconds;

        public WeaponResponsivenessSpec(
            string weaponClassId,
            float sprintToFireSeconds,
            float adsFromSprintSeconds,
            float reloadCancelThreshold01,
            float fireBufferWindowSeconds = 0.110f,
            float meleeBufferWindowSeconds = 0.120f)
        {
            WeaponClassId = weaponClassId;
            SprintToFireSeconds = sprintToFireSeconds;
            AdsFromSprintSeconds = adsFromSprintSeconds;
            ReloadCancelThreshold01 = reloadCancelThreshold01;
            FireBufferWindowSeconds = fireBufferWindowSeconds;
            MeleeBufferWindowSeconds = meleeBufferWindowSeconds;
        }
    }

    /// <summary>
    /// Pure C# per-weapon sprint-to-fire, ADS-from-sprint, buffer window, and reload mag-in checkpoint presets.
    /// Zero engine dependencies (noEngineReferences: true).
    /// </summary>
    public static class WeaponResponsivenessProfile
    {
        public const float DefaultChamberSettleSeconds = 0.10f;

        private static readonly WeaponResponsivenessSpec PistolSpec =
            new WeaponResponsivenessSpec("Pistol", 0.11f, 0.14f, 0.70f, 0.110f, 0.120f);

        private static readonly WeaponResponsivenessSpec SmgSpec =
            new WeaponResponsivenessSpec("SMG", 0.13f, 0.17f, 0.72f, 0.110f, 0.120f);

        private static readonly WeaponResponsivenessSpec AssaultRifleSpec =
            new WeaponResponsivenessSpec("AR", 0.16f, 0.21f, 0.74f, 0.110f, 0.120f);

        private static readonly WeaponResponsivenessSpec ShotgunSpec =
            new WeaponResponsivenessSpec("Shotgun", 0.18f, 0.23f, 0.50f, 0.120f, 0.120f);

        private static readonly WeaponResponsivenessSpec DmrHeavySpec =
            new WeaponResponsivenessSpec("DMR", 0.20f, 0.25f, 0.76f, 0.110f, 0.120f);

        public static WeaponResponsivenessSpec GetSpecForWeapon(WeaponId weaponId)
        {
            return GetSpecForWeapon(weaponId.Value);
        }

        public static WeaponResponsivenessSpec GetSpecForWeapon(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId))
                return AssaultRifleSpec;

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "pistol", StringComparison.OrdinalIgnoreCase))
            {
                return PistolSpec;
            }

            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "smg", StringComparison.OrdinalIgnoreCase))
            {
                return SmgSpec;
            }

            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "ar", StringComparison.OrdinalIgnoreCase))
            {
                return AssaultRifleSpec;
            }

            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "shotgun", StringComparison.OrdinalIgnoreCase))
            {
                return ShotgunSpec;
            }

            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "dmr", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "heavy", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "wonder", StringComparison.OrdinalIgnoreCase))
            {
                return DmrHeavySpec;
            }

            return AssaultRifleSpec;
        }
    }
}
