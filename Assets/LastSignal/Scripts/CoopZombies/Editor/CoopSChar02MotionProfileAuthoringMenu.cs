using System;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S-CHAR-02 Editor authoring tool:
    /// Generates VMP_M9_Tact9mm.asset and VMP_Rifle_Template.asset under Assets/LastSignal/Config/Weapons/
    /// and registers them in CoopPolygonThemeCatalog.asset (D-001 indirection).
    /// </summary>
    public static class CoopSChar02MotionProfileAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/S-CHAR-02: Build ViewModel Motion Profiles & Register Catalog";
        private const string WeaponsConfigDir = "Assets/LastSignal/Config/Weapons";
        private const string M9ProfilePath = "Assets/LastSignal/Config/Weapons/VMP_M9_Tact9mm.asset";
        private const string RifleTemplateProfilePath = "Assets/LastSignal/Config/Weapons/VMP_Rifle_Template.asset";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        [MenuItem(MenuPath)]
        public static void BuildAllSChar02Assets()
        {
            EnsureFolder(WeaponsConfigDir);

            ViewModelMotionProfile m9Profile = BuildOrUpdateM9Profile();
            ViewModelMotionProfile rifleProfile = BuildOrUpdateRifleTemplateProfile();
            RegisterInCatalog(m9Profile, rifleProfile);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[S-CHAR-02] Built {M9ProfilePath}, {RifleTemplateProfilePath}, and registered profiles in {ThemeCatalogPath}.");
        }

        private static ViewModelMotionProfile BuildOrUpdateM9Profile()
        {
            ViewModelMotionProfile profile = GetOrCreateProfile(M9ProfilePath);

            // Nimble sidearm framing & crisp ADS
            profile.HipPositionOffset = new Vector3(0.155f, -0.145f, 0.375f);
            profile.HipRotationEuler = new Vector3(1.0f, -5.0f, 0f);
            profile.AdsEyeReliefDistance = 0.24f;
            profile.AdsPositionOffset = Vector3.zero;
            profile.AdsRotationEuler = Vector3.zero;
            profile.AdsSpringFrequencyHz = 15.5f;
            profile.AdsSpringDamping = 0.96f;
            profile.AdsMotionMultiplier = 0.16f;

            // Idle & Walk
            profile.IdleBreathFrequencyHz = 1.65f;
            profile.IdleBreathVerticalAmplitude = 0.0020f;
            profile.IdleBreathRollDegrees = 0.35f;
            profile.WalkBobFrequencyHz = 9.4f;
            profile.WalkBobHorizontalAmplitude = 0.010f;
            profile.WalkBobVerticalAmplitude = 0.011f;
            profile.WalkBobRollDegrees = 1.15f;
            profile.WalkReferenceSpeedMps = 5.4f;

            // Sprint
            profile.SprintPositionOffset = new Vector3(-0.042f, -0.052f, -0.025f);
            profile.SprintRotationEuler = new Vector3(-16f, 24f, -9f);
            profile.SprintBobFrequencyHz = 13.8f;
            profile.SprintSwayAmplitude = 0.015f;
            profile.SprintSpringFrequencyHz = 12.5f;
            profile.SprintSpringDamping = 0.90f;

            // Jump / Land
            profile.JumpLiftVelocity = 0.34f;
            profile.LandDipScale = 0.013f;
            profile.MaxLandDipMeters = 0.050f;
            profile.LandPitchDegrees = 4.2f;
            profile.VerticalSpringFrequencyHz = 14f;
            profile.VerticalSpringDamping = 0.70f;

            // Mouse Sway
            profile.SwayPositionScale = 0.0017f;
            profile.MaxSwayPosition = 0.022f;
            profile.SwayYawScale = 0.16f;
            profile.SwayPitchScale = 0.12f;
            profile.MaxSwayYawDegrees = 3.6f;
            profile.MaxSwayPitchDegrees = 2.8f;
            profile.StrafeRollDegrees = 2.2f;
            profile.SwaySpringFrequencyHz = 13.5f;
            profile.SwaySpringDamping = 0.84f;

            // Recoil (snappy 9mm slide kick ~1.5 cm rearward)
            profile.RecoilKickBackVelocity = -2.6f;
            profile.RecoilKickUpVelocity = 0.55f;
            profile.RecoilPitchVelocity = 110f;
            profile.RecoilYawRandomVelocity = 18f;
            profile.RecoilRollRandomVelocity = 36f;
            profile.RecoilAdsScale = 0.55f;
            profile.RecoilPosSpringFrequencyHz = 16f;
            profile.RecoilPosSpringDamping = 0.60f;
            profile.RecoilRotSpringFrequencyHz = 16f;
            profile.RecoilRotSpringDamping = 0.58f;

            // 5-Stage Pistol Reload
            profile.ReloadSpringFrequencyHz = 14f;
            profile.ReloadSpringDamping = 0.86f;
            profile.ReloadLockPosOffset = new Vector3(0.010f, -0.040f, -0.015f);
            profile.ReloadLockEuler = new Vector3(10f, -8f, 16f);
            profile.ReloadMagOutPosOffset = new Vector3(-0.018f, -0.088f, -0.022f);
            profile.ReloadMagOutEuler = new Vector3(18f, -14f, 28f);
            profile.MagOutHandPullOffset = new Vector3(0f, -0.14f, -0.02f);
            profile.MagOutReleaseJoltVelocity = new Vector3(0f, -0.18f, -0.08f);
            profile.ReloadMagInPosOffset = new Vector3(-0.005f, -0.056f, -0.014f);
            profile.ReloadMagInEuler = new Vector3(12f, -9f, 20f);
            profile.MagInSeatImpulseVelocity = new Vector3(0f, 0.30f, 0.04f);
            profile.ReloadChamberPosOffset = new Vector3(0.005f, -0.026f, -0.016f);
            profile.ReloadChamberEuler = new Vector3(6f, -4f, 10f);
            profile.ChamberHandStartLocalOffset = new Vector3(-0.018f, 0.058f, 0.025f);
            profile.ChamberHandRackDelta = new Vector3(0f, 0f, -0.055f);

            // Melee [V]
            profile.MeleeDurationSeconds = 0.32f;
            profile.MeleeWindupPosOffset = new Vector3(0.040f, 0.020f, -0.050f);
            profile.MeleeWindupEuler = new Vector3(-12f, 16f, -14f);
            profile.MeleeStrikePosOffset = new Vector3(-0.075f, -0.035f, 0.175f);
            profile.MeleeStrikeEuler = new Vector3(20f, -32f, 26f);
            profile.MeleeImpactKickVelocity = new Vector3(0f, -0.12f, 0.48f);
            profile.MeleeRecoverySpringFrequencyHz = 17f;
            profile.MeleeRecoverySpringDamping = 0.72f;

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static ViewModelMotionProfile BuildOrUpdateRifleTemplateProfile()
        {
            ViewModelMotionProfile profile = GetOrCreateProfile(RifleTemplateProfilePath);

            // Weightier carbine/SMG/DMR fallback template
            profile.HipPositionOffset = new Vector3(0.145f, -0.155f, 0.355f);
            profile.HipRotationEuler = new Vector3(1.5f, -5.0f, 1.0f);
            profile.AdsEyeReliefDistance = 0.24f;
            profile.AdsPositionOffset = Vector3.zero;
            profile.AdsRotationEuler = Vector3.zero;
            profile.AdsSpringFrequencyHz = 12.5f;
            profile.AdsSpringDamping = 0.94f;
            profile.AdsMotionMultiplier = 0.15f;

            profile.IdleBreathFrequencyHz = 1.45f;
            profile.IdleBreathVerticalAmplitude = 0.0022f;
            profile.IdleBreathRollDegrees = 0.30f;
            profile.WalkBobFrequencyHz = 9.0f;
            profile.WalkBobHorizontalAmplitude = 0.011f;
            profile.WalkBobVerticalAmplitude = 0.012f;
            profile.WalkBobRollDegrees = 1.0f;
            profile.WalkReferenceSpeedMps = 5.4f;

            profile.SprintPositionOffset = new Vector3(-0.048f, -0.058f, -0.032f);
            profile.SprintRotationEuler = new Vector3(-18f, 28f, -10f);
            profile.SprintBobFrequencyHz = 13.2f;
            profile.SprintSwayAmplitude = 0.017f;
            profile.SprintSpringFrequencyHz = 10.5f;
            profile.SprintSpringDamping = 0.88f;

            profile.JumpLiftVelocity = 0.28f;
            profile.LandDipScale = 0.015f;
            profile.MaxLandDipMeters = 0.058f;
            profile.LandPitchDegrees = 4.8f;
            profile.VerticalSpringFrequencyHz = 12f;
            profile.VerticalSpringDamping = 0.66f;

            profile.SwayPositionScale = 0.0015f;
            profile.MaxSwayPosition = 0.020f;
            profile.SwayYawScale = 0.14f;
            profile.SwayPitchScale = 0.10f;
            profile.MaxSwayYawDegrees = 3.2f;
            profile.MaxSwayPitchDegrees = 2.4f;
            profile.StrafeRollDegrees = 2.4f;
            profile.SwaySpringFrequencyHz = 11f;
            profile.SwaySpringDamping = 0.82f;

            profile.RecoilKickBackVelocity = -2.2f;
            profile.RecoilKickUpVelocity = 0.42f;
            profile.RecoilPitchVelocity = 85f;
            profile.RecoilYawRandomVelocity = 20f;
            profile.RecoilRollRandomVelocity = 28f;
            profile.RecoilAdsScale = 0.52f;
            profile.RecoilPosSpringFrequencyHz = 15f;
            profile.RecoilPosSpringDamping = 0.62f;
            profile.RecoilRotSpringFrequencyHz = 15f;
            profile.RecoilRotSpringDamping = 0.60f;

            profile.ReloadSpringFrequencyHz = 12f;
            profile.ReloadSpringDamping = 0.85f;
            profile.ReloadLockPosOffset = new Vector3(0.012f, -0.045f, -0.015f);
            profile.ReloadLockEuler = new Vector3(10f, -8f, 16f);
            profile.ReloadMagOutPosOffset = new Vector3(-0.022f, -0.095f, -0.025f);
            profile.ReloadMagOutEuler = new Vector3(20f, -14f, 28f);
            profile.MagOutHandPullOffset = new Vector3(0f, -0.15f, -0.02f);
            profile.MagOutReleaseJoltVelocity = new Vector3(0f, -0.16f, -0.07f);
            profile.ReloadMagInPosOffset = new Vector3(-0.006f, -0.064f, -0.015f);
            profile.ReloadMagInEuler = new Vector3(12f, -9f, 20f);
            profile.MagInSeatImpulseVelocity = new Vector3(0f, 0.26f, 0.04f);
            profile.ReloadChamberPosOffset = new Vector3(0.008f, -0.030f, -0.018f);
            profile.ReloadChamberEuler = new Vector3(6f, -5f, 12f);
            profile.ChamberHandStartLocalOffset = new Vector3(-0.025f, 0.050f, 0.020f);
            profile.ChamberHandRackDelta = new Vector3(0f, 0f, -0.075f);

            profile.MeleeDurationSeconds = 0.36f;
            profile.MeleeWindupPosOffset = new Vector3(0.050f, 0.025f, -0.060f);
            profile.MeleeWindupEuler = new Vector3(-14f, 18f, -16f);
            profile.MeleeStrikePosOffset = new Vector3(-0.085f, -0.040f, 0.185f);
            profile.MeleeStrikeEuler = new Vector3(22f, -34f, 28f);
            profile.MeleeImpactKickVelocity = new Vector3(0f, -0.12f, 0.44f);
            profile.MeleeRecoverySpringFrequencyHz = 15.5f;
            profile.MeleeRecoverySpringDamping = 0.72f;

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static ViewModelMotionProfile GetOrCreateProfile(string assetPath)
        {
            ViewModelMotionProfile existing = AssetDatabase.LoadAssetAtPath<ViewModelMotionProfile>(assetPath);
            if (existing != null)
                return existing;

            ViewModelMotionProfile created = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            AssetDatabase.CreateAsset(created, assetPath);
            return created;
        }

        private static void RegisterInCatalog(ViewModelMotionProfile m9Profile, ViewModelMotionProfile rifleProfile)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
                throw new InvalidOperationException($"[S-CHAR-02] Missing CoopPolygonThemeCatalog at {ThemeCatalogPath}");

            catalog.DefaultFirearmMotionProfile = rifleProfile;
            catalog.ViewModelMotionProfiles = new[]
            {
                new PolygonViewModelMotionEntry { WeaponId = "wpn_m9_9mm", Profile = m9Profile },
                new PolygonViewModelMotionEntry { WeaponId = "wpn_357_revolver", Profile = m9Profile },
            };
            EditorUtility.SetDirty(catalog);
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
                return;

            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
