using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class WeaponGripCalibrationDomainTests
    {
        [Test]
        public void AllCanonicalWeapons_ResolveCorrectClass_AndPassSlideClearanceInvariant()
        {
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass("wpn_m9_9mm"), Is.EqualTo(WeaponGripClass.Pistol));
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass("m9_tact_9mm"), Is.EqualTo(WeaponGripClass.Pistol));
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass("wpn_m870_pump"), Is.EqualTo(WeaponGripClass.Shotgun));
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass("m870_pump"), Is.EqualTo(WeaponGripClass.Shotgun));
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass("wpn_arc_disruptor"), Is.EqualTo(WeaponGripClass.LongGun));
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass("wpn_crowbar_melee"), Is.EqualTo(WeaponGripClass.Melee));
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass("crowbar"), Is.EqualTo(WeaponGripClass.Melee));
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass("wpn_ar556_carbine"), Is.EqualTo(WeaponGripClass.LongGun));
            Assert.That(WeaponGripCalibrationDomain.ResolveWeaponGripClass(null), Is.EqualTo(WeaponGripClass.Pistol));

            var cases = new[]
            {
                ("wpn_m9_9mm", 0.0577f),
                ("wpn_m870_pump", 0.0473f),
                ("wpn_arc_disruptor", 0.0396f),
                ("wpn_ar556_carbine", 0.0200f)
            };

            for (int i = 0; i < cases.Length; i++)
            {
                WeaponGripProfileData profile = WeaponGripCalibrationDomain.GetDefaultProfile(cases[i].Item1);
                float muzzleY = cases[i].Item2;

                WeaponGripCalibrationDomain.ComputeClearedGripPositions(
                    in profile, muzzleY, isThirdPerson: false, out Float3 fpGripR, out Float3 fpGripL);
                WeaponGripCalibrationDomain.ComputeClearedGripPositions(
                    in profile, muzzleY, isThirdPerson: true, out Float3 tpGripR, out Float3 tpGripL);

                Assert.That(
                    WeaponGripCalibrationDomain.IsHandBelowSlideClearance(
                        fpGripR.Y, muzzleY, WeaponGripCalibrationDomain.DefaultMinSlideClearanceMeters),
                    Is.True,
                    $"1P Grip_R exceeded slide clearance on {cases[i].Item1}");
                Assert.That(
                    WeaponGripCalibrationDomain.IsHandBelowSlideClearance(
                        tpGripR.Y, muzzleY, WeaponGripCalibrationDomain.DefaultMinSlideClearanceMeters),
                    Is.True,
                    $"3P Grip_R exceeded slide clearance on {cases[i].Item1}");

                float leftClearance = profile.GripClass == WeaponGripClass.Pistol
                    ? WeaponGripCalibrationDomain.DefaultMinSlideClearanceMeters
                    : WeaponGripCalibrationDomain.DefaultLongGunLeftHandClearanceMeters;

                Assert.That(
                    WeaponGripCalibrationDomain.IsHandBelowSlideClearance(fpGripL.Y, muzzleY, leftClearance),
                    Is.True,
                    $"1P Grip_L exceeded slide clearance on {cases[i].Item1}");
                Assert.That(
                    WeaponGripCalibrationDomain.IsHandBelowSlideClearance(tpGripL.Y, muzzleY, leftClearance),
                    Is.True,
                    $"3P Grip_L exceeded slide clearance on {cases[i].Item1}");
            }
        }

        [Test]
        public void Firearms_AdsAnchorConvergesToZeroX_AndCrowbarDisablesLeftHandAndAds()
        {
            string[] firearms = { "wpn_m9_9mm", "wpn_m870_pump", "wpn_arc_disruptor" };
            for (int i = 0; i < firearms.Length; i++)
            {
                WeaponGripProfileData profile = WeaponGripCalibrationDomain.GetDefaultProfile(firearms[i]);
                Assert.That(profile.UsesLeftHandSupport, Is.True);
                Assert.That(profile.SupportsAds, Is.True);
                Assert.That(profile.FirstPersonAdsAnchor.X, Is.EqualTo(0.0f).Within(0.0001f));
                Assert.That(profile.FirstPersonHipAnchor.Z, Is.InRange(0.40f, 0.44f));
                Assert.That(profile.FirstPersonHipAnchor.Y, Is.InRange(-0.20f, -0.17f));

                float adsBlend = 0f;
                for (int step = 0; step < 30; step++)
                {
                    adsBlend = WeaponGripCalibrationDomain.StepExponentialBlend(
                        adsBlend, 1f, WeaponGripCalibrationDomain.AdsBlendRate, 0.02f);
                }

                Float3 anchor = WeaponGripCalibrationDomain.InterpolateFirstPersonAnchor(in profile, adsBlend);
                Assert.That(anchor.X, Is.EqualTo(0.0f).Within(0.001f));
                Assert.That(anchor.Y, Is.EqualTo(profile.FirstPersonAdsAnchor.Y).Within(0.001f));
                Assert.That(anchor.Z, Is.EqualTo(profile.FirstPersonAdsAnchor.Z).Within(0.001f));
            }

            WeaponGripProfileData crowbar = WeaponGripCalibrationDomain.GetDefaultProfile("wpn_crowbar_melee");
            Assert.That(crowbar.GripClass, Is.EqualTo(WeaponGripClass.Melee));
            Assert.That(crowbar.UsesLeftHandSupport, Is.False);
            Assert.That(crowbar.SupportsAds, Is.False);
            Assert.That(
                WeaponGripCalibrationDomain.StepLeftHandIkWeight(
                    1f, FirstPersonReloadStage.Ready, false, false, crowbar.UsesLeftHandSupport, 0.02f),
                Is.EqualTo(0f).Within(0.0001f));

            Float3 crowbarAnchor = WeaponGripCalibrationDomain.InterpolateFirstPersonAnchor(in crowbar, 1f);
            Assert.That(crowbarAnchor, Is.EqualTo(crowbar.FirstPersonHipAnchor));
        }

        [Test]
        public void ActiveReload_DetachesLeftHandOnMagOutAndMagIn_AndRelocksOnChamber()
        {
            Assert.That(
                WeaponGripCalibrationDomain.ResolveReloadLeftHandIkTargetWeight(
                    FirstPersonReloadStage.MagOut, true, false, true),
                Is.EqualTo(0f).Within(0.0001f));
            Assert.That(
                WeaponGripCalibrationDomain.ResolveReloadLeftHandIkTargetWeight(
                    FirstPersonReloadStage.MagIn, true, false, true),
                Is.EqualTo(0f).Within(0.0001f));
            Assert.That(
                WeaponGripCalibrationDomain.ResolveReloadLeftHandIkTargetWeight(
                    FirstPersonReloadStage.Chambered, true, false, true),
                Is.EqualTo(1f).Within(0.0001f));
            Assert.That(
                WeaponGripCalibrationDomain.ResolveReloadLeftHandIkTargetWeight(
                    FirstPersonReloadStage.Ready, false, false, true),
                Is.EqualTo(1f).Within(0.0001f));
            Assert.That(
                WeaponGripCalibrationDomain.ResolveReloadLeftHandIkTargetWeight(
                    FirstPersonReloadStage.Ready, false, isShoving: true, usesLeftHandSupport: true),
                Is.EqualTo(0f).Within(0.0001f));

            float weight = 1f;
            for (int i = 0; i < 30; i++)
            {
                weight = WeaponGripCalibrationDomain.StepLeftHandIkWeight(
                    weight, FirstPersonReloadStage.MagOut, true, false, true, 0.02f);
            }
            Assert.That(weight, Is.LessThan(0.01f));

            for (int i = 0; i < 30; i++)
            {
                weight = WeaponGripCalibrationDomain.StepLeftHandIkWeight(
                    weight, FirstPersonReloadStage.Chambered, true, false, true, 0.02f);
            }
            Assert.That(weight, Is.GreaterThan(0.99f));
        }

        [Test]
        public void ElbowHints_AndSanitization_MatchCanonicalSChar09ValuesAndRejectNaN()
        {
            Assert.That(WeaponGripCalibrationDomain.CanonicalFirstPersonRightElbowHint, Is.EqualTo(new Float3(0.38f, -0.34f, 0.08f)));
            Assert.That(WeaponGripCalibrationDomain.CanonicalFirstPersonLeftElbowHint, Is.EqualTo(new Float3(-0.36f, -0.34f, 0.12f)));
            Assert.That(WeaponGripCalibrationDomain.CanonicalThirdPersonRightElbowHint, Is.EqualTo(new Float3(0.28f, 1.04f, 0.10f)));
            Assert.That(WeaponGripCalibrationDomain.CanonicalThirdPersonLeftElbowHint, Is.EqualTo(new Float3(-0.26f, 1.04f, 0.16f)));

            Assert.That(WeaponGripCalibrationDomain.IsHandBelowSlideClearance(float.NaN, 0.05f), Is.False);
            Assert.That(WeaponGripCalibrationDomain.IsHandBelowSlideClearance(0.0f, float.PositiveInfinity), Is.False);

            Float3 clamped = WeaponGripCalibrationDomain.ClampGripBelowSlideClearance(
                new Float3(float.NaN, 0.25f, float.NegativeInfinity), 0.05f, 0.045f);
            Assert.That(clamped.IsFinite, Is.True);
            Assert.That(clamped.Y, Is.LessThanOrEqualTo(0.0051f));

            float spikedBlend = WeaponGripCalibrationDomain.StepExponentialBlend(0f, 1f, 14f, 10.0f);
            float expectedClamped = WeaponGripCalibrationDomain.StepExponentialBlend(0f, 1f, 14f, WeaponGripCalibrationDomain.MaxDeltaTimeSeconds);
            Assert.That(spikedBlend, Is.EqualTo(expectedClamped).Within(0.0001f));

            float nanBlend = WeaponGripCalibrationDomain.StepExponentialBlend(float.NaN, float.PositiveInfinity, float.NaN, float.NaN);
            Assert.That(WeaponGripCalibrationDomain.IsFiniteScalar(nanBlend), Is.True);

            Float3 tpPivot = WeaponGripCalibrationDomain.StepThirdPersonPivotOffset(
                new Float3(float.NaN, 1.3f, float.PositiveInfinity),
                in WeaponGripCalibrationDomain.M870Profile,
                adsWeight01: 1f,
                crouchWeight01: 0f,
                dt: -1f);
            Assert.That(tpPivot.IsFinite, Is.True);
        }
    }
}
