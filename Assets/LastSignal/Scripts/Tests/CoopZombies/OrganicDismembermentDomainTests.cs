using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class OrganicDismembermentDomainTests
    {
        [Test]
        public void M9Headshots_FirstManglesWithoutObliterating_SecondObliterates()
        {
            var state = default(OrganicDismembermentState);
            state.InitializeForArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            // M9 Tact-9mm at 5m: E_impact = 28 * (1.15 - 0.55 * (5 / 20)) = 28 * 1.0125 = 28.35
            LimbDamageResult firstShot = state.ApplyLimbImpact(
                LimbZone.Head,
                damage: 70f,
                dismemberEnergy: OrganicDismembermentCalculator.M9BaseDismemberEnergy,
                distanceMeters: 5.0f,
                effectiveRangeMeters: OrganicDismembermentCalculator.M9EffectiveRangeMeters);

            Assert.That(firstShot.EnteredHeadMangled, Is.True, "1st M9 headshot must mangle jaw/cranium.");
            Assert.That(firstShot.EnteredHeadObliterated, Is.False, "1st M9 headshot must not obliterate head.");
            Assert.That(firstShot.IsFatalFromDismemberment, Is.False);
            Assert.That(firstShot.FullMask, Is.EqualTo(DismembermentMask.HeadMangled));
            Assert.That(firstShot.WoundRadiusMeters, Is.InRange(0.07f, 0.22f));

            LimbDamageResult secondShot = state.ApplyLimbImpact(
                LimbZone.Head,
                damage: 70f,
                dismemberEnergy: OrganicDismembermentCalculator.M9BaseDismemberEnergy,
                distanceMeters: 5.0f,
                effectiveRangeMeters: OrganicDismembermentCalculator.M9EffectiveRangeMeters);

            Assert.That(secondShot.EnteredHeadMangled, Is.False);
            Assert.That(secondShot.EnteredHeadObliterated, Is.True, "2nd M9 headshot must trigger HeadObliterated.");
            Assert.That(secondShot.IsFatalFromDismemberment, Is.True);
            Assert.That((secondShot.FullMask & DismembermentMask.HeadObliterated) != 0, Is.True);
        }

        [Test]
        public void M870CloseRangeBlast_InstantlyObliteratesHead()
        {
            var state = default(OrganicDismembermentState);
            state.InitializeForArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            float pointBlankBlastEnergy = OrganicDismembermentCalculator.M870PelletDismemberEnergy *
                                          OrganicDismembermentCalculator.M870PelletCount;

            LimbDamageResult blast = state.ApplyLimbImpact(
                LimbZone.Head,
                damage: 192f,
                dismemberEnergy: pointBlankBlastEnergy,
                distanceMeters: 3.0f,
                effectiveRangeMeters: OrganicDismembermentCalculator.M870EffectiveRangeMeters);

            Assert.That(blast.EnteredHeadObliterated, Is.True, "Point-blank M870 blast must instantly obliterate head.");
            Assert.That(blast.IsFatalFromDismemberment, Is.True);
            Assert.That((blast.FullMask & DismembermentMask.HeadObliterated) != 0, Is.True);
            Assert.That(blast.WoundRadiusMeters, Is.EqualTo(0.22f).Within(0.0001f));
        }

        [Test]
        public void UpperArmSever_AutomaticallySetsForearmBit_AndLegSeverSetsFlag()
        {
            var state = default(OrganicDismembermentState);
            state.InitializeForArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            LimbDamageResult leftArmSever = state.ApplyLimbImpact(
                LimbZone.LeftUpperArm,
                damage: 50f,
                dismemberEnergy: 60f,
                distanceMeters: 2.0f,
                effectiveRangeMeters: 12.0f);

            Assert.That((leftArmSever.NewlySeveredFlags & DismembermentMask.LeftUpperArm) != 0, Is.True);
            Assert.That((leftArmSever.NewlySeveredFlags & DismembermentMask.LeftForearm) != 0, Is.True,
                "Severing LeftUpperArm must automatically set LeftForearm bit.");
            Assert.That((leftArmSever.FullMask & (DismembermentMask.LeftUpperArm | DismembermentMask.LeftForearm)) != 0, Is.True);

            LimbDamageResult rightArmSever = state.ApplyLimbImpact(
                LimbZone.RightUpperArm,
                damage: 50f,
                dismemberEnergy: 60f,
                distanceMeters: 2.0f,
                effectiveRangeMeters: 12.0f);

            Assert.That((rightArmSever.NewlySeveredFlags & DismembermentMask.RightUpperArm) != 0, Is.True);
            Assert.That((rightArmSever.NewlySeveredFlags & DismembermentMask.RightForearm) != 0, Is.True);

            LimbDamageResult legSever = state.ApplyLimbImpact(
                LimbZone.LeftLeg,
                damage: 55f,
                dismemberEnergy: 70f,
                distanceMeters: 2.0f,
                effectiveRangeMeters: 12.0f);

            Assert.That(legSever.EnteredLegSevered, Is.True);
            Assert.That((legSever.FullMask & DismembermentMask.LeftLeg) != 0, Is.True);
        }

        [Test]
        public void CaliberFalloffAndWoundRadius_MatchExactMathematicalSpec()
        {
            float pointBlank = OrganicDismembermentCalculator.ComputeImpactEnergy(28.0f, 0.0f, 20.0f);
            Assert.That(pointBlank, Is.EqualTo(28.0f * 1.15f).Within(0.001f));

            float atEffectiveRange = OrganicDismembermentCalculator.ComputeImpactEnergy(28.0f, 20.0f, 20.0f);
            Assert.That(atEffectiveRange, Is.EqualTo(28.0f * 0.60f).Within(0.001f));

            float farClamp = OrganicDismembermentCalculator.ComputeImpactEnergy(28.0f, 100.0f, 20.0f);
            Assert.That(farClamp, Is.EqualTo(28.0f * 0.40f).Within(0.001f));

            Assert.That(OrganicDismembermentCalculator.ComputeWoundRadiusMeters(0f), Is.EqualTo(0.07f).Within(0.0001f));
            Assert.That(OrganicDismembermentCalculator.ComputeWoundRadiusMeters(25f), Is.EqualTo(0.065f + 0.0018f * 25f).Within(0.0001f));
            Assert.That(OrganicDismembermentCalculator.ComputeWoundRadiusMeters(200f), Is.EqualTo(0.22f).Within(0.0001f));
        }

        [Test]
        public void ArchetypePresets_AndReset_RestoreCleanState()
        {
            var state = default(OrganicDismembermentState);

            state.InitializeForArchetype(OrganicDismembermentCalculator.ArchetypeBrute);
            Assert.That(state.HeadHp, Is.EqualTo(150.0f));
            Assert.That(state.LeftArmHp, Is.EqualTo(120.0f));
            Assert.That(state.LeftLegHp, Is.EqualTo(135.0f));

            // 1st M9 shot on Brute does NOT mangle head (threshold 65 > ~28)
            LimbDamageResult bruteHit = state.ApplyLimbImpact(LimbZone.Head, 32f, 28f, 4f, 20f);
            Assert.That(bruteHit.EnteredHeadMangled, Is.False);
            Assert.That(bruteHit.EnteredHeadObliterated, Is.False);

            // Sever a leg then Reset
            state.ApplyLimbImpact(LimbZone.LeftLeg, 150f, 150f, 1f, 12f);
            Assert.That((state.Mask & DismembermentMask.LeftLeg) != 0, Is.True);

            state.Reset(OrganicDismembermentCalculator.ArchetypeStalker);
            Assert.That(state.Mask, Is.EqualTo(DismembermentMask.None));
            Assert.That(state.HeadHp, Is.EqualTo(42.0f));
            Assert.That(state.LeftArmHp, Is.EqualTo(35.0f));
            Assert.That(state.RightArmHp, Is.EqualTo(35.0f));
            Assert.That(state.LeftLegHp, Is.EqualTo(40.0f));
            Assert.That(state.RightLegHp, Is.EqualTo(40.0f));
        }

        [Test]
        public void InvalidInputs_NaNInfinityNegative_AreSafelyGuarded()
        {
            var state = default(OrganicDismembermentState);
            state.InitializeForArchetype(OrganicDismembermentCalculator.ArchetypeCrawler);

            Assert.That(state.HeadHp, Is.EqualTo(40.0f));
            Assert.That(state.LeftArmHp, Is.EqualTo(32.0f));
            Assert.That(state.LeftLegHp, Is.EqualTo(30.0f));

            LimbDamageResult noop = state.ApplyLimbImpact(LimbZone.Head, float.NaN, float.PositiveInfinity, float.NaN, -5f);
            Assert.That(noop.NewlySeveredFlags, Is.EqualTo(DismembermentMask.None));
            Assert.That(noop.FullMask, Is.EqualTo(DismembermentMask.None));
            Assert.That(state.HeadHp, Is.EqualTo(40.0f));
        }

        [Test]
        public void NonLethalHeadImpact_WithFatalObliterationDisabled_ManglesWithoutObliterating()
        {
            var state = default(OrganicDismembermentState);
            state.InitializeForArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            for (int i = 0; i < 4; i++)
            {
                LimbDamageResult res = state.ApplyLimbImpact(
                    LimbZone.Head,
                    damage: 70f,
                    dismemberEnergy: 28f,
                    distanceMeters: 5.0f,
                    effectiveRangeMeters: 20.0f,
                    allowFatalHeadObliteration: false);

                Assert.That(res.EnteredHeadObliterated, Is.False,
                    "Non-lethal headshots must never trigger HeadObliterated while zombie is still alive.");
                Assert.That(res.IsFatalFromDismemberment, Is.False);
            }

            Assert.That((state.Mask & DismembermentMask.HeadMangled) != 0, Is.True);
            Assert.That((state.Mask & DismembermentMask.HeadObliterated) == 0, Is.True);
            Assert.That(state.HeadHp, Is.GreaterThanOrEqualTo(1.0f));
        }
    }
}
