using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    [Serializable]
    public struct WeaponGripCatalogEntry
    {
        public string WeaponId;
        public WeaponGripClass GripClass;
        public Vector3 FirstPersonHipAnchor;
        public Vector3 FirstPersonAdsAnchor;
        public Vector3 FirstPersonGripRLocal;
        public Vector3 FirstPersonGripLRelativeOffset;
        public Vector3 ThirdPersonGripRLocal;
        public Vector3 ThirdPersonGripLRelativeOffset;
        public Vector3 FirstPersonRightElbowHintLocal;
        public Vector3 FirstPersonLeftElbowHintLocal;
        public Vector3 ThirdPersonRightElbowHintLocal;
        public Vector3 ThirdPersonLeftElbowHintLocal;
        public Vector3 ThirdPersonHighReadyPivotOffset;
        public Vector3 ThirdPersonAdsPivotOffset;
        public float MinSlideClearanceMeters;
        public bool UsesLeftHandSupport;
        public bool SupportsAds;

        public WeaponGripProfileData ToDomainProfile()
        {
            return new WeaponGripProfileData(
                WeaponId,
                GripClass,
                ToFloat3(FirstPersonHipAnchor),
                ToFloat3(FirstPersonAdsAnchor),
                ToFloat3(FirstPersonGripRLocal),
                ToFloat3(FirstPersonGripLRelativeOffset),
                ToFloat3(ThirdPersonGripRLocal),
                ToFloat3(ThirdPersonGripLRelativeOffset),
                ToFloat3(FirstPersonRightElbowHintLocal),
                ToFloat3(FirstPersonLeftElbowHintLocal),
                ToFloat3(ThirdPersonRightElbowHintLocal),
                ToFloat3(ThirdPersonLeftElbowHintLocal),
                ToFloat3(ThirdPersonHighReadyPivotOffset),
                ToFloat3(ThirdPersonAdsPivotOffset),
                MinSlideClearanceMeters,
                UsesLeftHandSupport,
                SupportsAds);
        }

        public static WeaponGripCatalogEntry FromDomainProfile(in WeaponGripProfileData data)
        {
            return new WeaponGripCatalogEntry
            {
                WeaponId = data.WeaponId,
                GripClass = data.GripClass,
                FirstPersonHipAnchor = ToVector3(data.FirstPersonHipAnchor),
                FirstPersonAdsAnchor = ToVector3(data.FirstPersonAdsAnchor),
                FirstPersonGripRLocal = ToVector3(data.FirstPersonGripRLocal),
                FirstPersonGripLRelativeOffset = ToVector3(data.FirstPersonGripLRelativeOffset),
                ThirdPersonGripRLocal = ToVector3(data.ThirdPersonGripRLocal),
                ThirdPersonGripLRelativeOffset = ToVector3(data.ThirdPersonGripLRelativeOffset),
                FirstPersonRightElbowHintLocal = ToVector3(data.FirstPersonRightElbowHintLocal),
                FirstPersonLeftElbowHintLocal = ToVector3(data.FirstPersonLeftElbowHintLocal),
                ThirdPersonRightElbowHintLocal = ToVector3(data.ThirdPersonRightElbowHintLocal),
                ThirdPersonLeftElbowHintLocal = ToVector3(data.ThirdPersonLeftElbowHintLocal),
                ThirdPersonHighReadyPivotOffset = ToVector3(data.ThirdPersonHighReadyPivotOffset),
                ThirdPersonAdsPivotOffset = ToVector3(data.ThirdPersonAdsPivotOffset),
                MinSlideClearanceMeters = data.MinSlideClearanceMeters,
                UsesLeftHandSupport = data.UsesLeftHandSupport,
                SupportsAds = data.SupportsAds
            };
        }

        private static Float3 ToFloat3(Vector3 v) => new Float3(v.x, v.y, v.z);
        private static Vector3 ToVector3(Float3 v) => new Vector3(v.X, v.Y, v.Z);
    }

    /// <summary>
    /// S-CHAR-09 Data-Driven Per-Weapon 1P & 3P Grip Calibration Catalog (D-001).
    /// Zero-allocation runtime lookup with deterministic Domain fallback.
    /// </summary>
    [CreateAssetMenu(menuName = "Last Signal/Coop Zombies/Weapon Grip Catalog", fileName = "CoopWeaponGripCatalog")]
    public sealed class CoopWeaponGripCatalog : ScriptableObject
    {
        public WeaponGripCatalogEntry[] Entries = Array.Empty<WeaponGripCatalogEntry>();

        public WeaponGripProfileData ResolveProfile(string weaponId)
        {
            string normalized = WeaponGripCalibrationDomain.NormalizeWeaponId(weaponId);
            if (Entries != null)
            {
                for (int i = 0; i < Entries.Length; i++)
                {
                    string entryId = Entries[i].WeaponId;
                    if (string.IsNullOrEmpty(entryId))
                        continue;

                    if (string.Equals(entryId, weaponId, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(entryId, normalized, StringComparison.OrdinalIgnoreCase))
                    {
                        return Entries[i].ToDomainProfile();
                    }
                }
            }

            return WeaponGripCalibrationDomain.GetDefaultProfile(normalized);
        }

        public void PopulateCanonicalDefaults()
        {
            Entries = new[]
            {
                WeaponGripCatalogEntry.FromDomainProfile(in WeaponGripCalibrationDomain.M9Profile),
                WeaponGripCatalogEntry.FromDomainProfile(in WeaponGripCalibrationDomain.M870Profile),
                WeaponGripCatalogEntry.FromDomainProfile(in WeaponGripCalibrationDomain.ArcDisruptorProfile),
                WeaponGripCatalogEntry.FromDomainProfile(in WeaponGripCalibrationDomain.CrowbarProfile)
            };
        }

        private void Reset()
        {
            PopulateCanonicalDefaults();
        }
    }
}
