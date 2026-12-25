using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class FirstPersonViewModelRigDomainTests
    {
        [Test]
        public void GetAnchorsForWeapon_MapsM9M870AndArcDisruptor()
        {
            FirstPersonWeaponAnchorProfile m9 = FirstPersonViewModelRigDomain.GetAnchorsForWeapon("M9");
            FirstPersonWeaponAnchorProfile m870 = FirstPersonViewModelRigDomain.GetAnchorsForWeapon("M870");
            FirstPersonWeaponAnchorProfile arc = FirstPersonViewModelRigDomain.GetAnchorsForWeapon("wpn_arc_disruptor");
            FirstPersonWeaponAnchorProfile fallback = FirstPersonViewModelRigDomain.GetAnchorsForWeapon(null);

            Assert.That(m9.HipLocalPosition, Is.EqualTo(FirstPersonViewModelRigDomain.PistolAnchorProfile.HipLocalPosition));
            Assert.That(fallback.HipLocalPosition, Is.EqualTo(FirstPersonViewModelRigDomain.PistolAnchorProfile.HipLocalPosition));
            Assert.That(m870.HipLocalPosition, Is.EqualTo(FirstPersonViewModelRigDomain.ShotgunAnchorProfile.HipLocalPosition));
            Assert.That(arc.HipLocalPosition, Is.EqualTo(FirstPersonViewModelRigDomain.ArcDisruptorAnchorProfile.HipLocalPosition));
            Assert.That(m9.SupportsTwoHandSupportGrip, Is.True);
            Assert.That(m870.SupportsTwoHandSupportGrip, Is.True);
            Assert.That(arc.SupportsTwoHandSupportGrip, Is.True);
        }

        [Test]
        public void ResolveTargetLeftHandIkWeight_FollowsFiveStageReloadLifecycle()
        {
            float ready = FirstPersonViewModelRigDomain.ResolveTargetLeftHandIkWeight(
                FirstPersonReloadStage.Ready, false, false, true);
            float reserveLocked = FirstPersonViewModelRigDomain.ResolveTargetLeftHandIkWeight(
                FirstPersonReloadStage.ReserveLocked, true, false, true);
            float magOut = FirstPersonViewModelRigDomain.ResolveTargetLeftHandIkWeight(
                FirstPersonReloadStage.MagOut, true, false, true);
            float magIn = FirstPersonViewModelRigDomain.ResolveTargetLeftHandIkWeight(
                FirstPersonReloadStage.MagIn, true, false, true);
            float chambered = FirstPersonViewModelRigDomain.ResolveTargetLeftHandIkWeight(
                FirstPersonReloadStage.Chambered, true, false, true);

            Assert.That(ready, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(reserveLocked, Is.InRange(0.5f, 0.8f));
            Assert.That(magOut, Is.LessThan(0.25f));
            Assert.That(magIn, Is.GreaterThan(0.8f));
            Assert.That(chambered, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void Step_ClampsDeltaTimeTo005AndSanitizesNaNInputs()
        {
            FirstPersonRigState dirty = new FirstPersonRigState
            {
                CurrentRightHandIkWeight = float.NaN,
                CurrentLeftHandIkWeight = float.PositiveInfinity,
                CurrentReloadRollDeg = float.NegativeInfinity,
                CurrentAdsBlend = float.NaN
            };

            FirstPersonRigStepInput input = new FirstPersonRigStepInput(
                deltaTime: 5.0f,
                adsFactor: 2.0f,
                reloadStage: FirstPersonReloadStage.MagOut,
                isReloading: true,
                isShoving: false,
                isTwoHandEquipped: true);

            FirstPersonRigState next = FirstPersonViewModelRigDomain.Step(dirty, input);

            Assert.That(FirstPersonViewModelRigDomain.IsFiniteScalar(next.CurrentRightHandIkWeight), Is.True);
            Assert.That(FirstPersonViewModelRigDomain.IsFiniteScalar(next.CurrentLeftHandIkWeight), Is.True);
            Assert.That(FirstPersonViewModelRigDomain.IsFiniteScalar(next.CurrentReloadRollDeg), Is.True);
            Assert.That(FirstPersonViewModelRigDomain.IsFiniteScalar(next.CurrentAdsBlend), Is.True);
            Assert.That(next.CurrentAdsBlend, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f));
            Assert.That(next.CurrentLeftHandIkWeight, Is.LessThan(1f));
            Assert.That(next.CurrentReloadRollDeg, Is.GreaterThan(0f));

            // Negative / NaN dt makes zero progress cleanly.
            FirstPersonRigState frozen = FirstPersonViewModelRigDomain.Step(
                next,
                new FirstPersonRigStepInput(float.NaN, 0f, FirstPersonReloadStage.Ready, false, false, true));
            Assert.That(frozen.CurrentAdsBlend, Is.EqualTo(next.CurrentAdsBlend).Within(0.0001f));
        }

        [Test]
        public void FrustumSafeElbowHints_AndAdsInterpolationStayInExpectedBounds()
        {
            Assert.That(FirstPersonViewModelRigDomain.FirstPersonRightElbowHintLocal.Y, Is.LessThan(0f));
            Assert.That(FirstPersonViewModelRigDomain.FirstPersonLeftElbowHintLocal.Y, Is.LessThan(0f));
            Assert.That(FirstPersonViewModelRigDomain.FirstPersonRightElbowHintLocal.X, Is.InRange(0.15f, 0.32f));
            Assert.That(FirstPersonViewModelRigDomain.FirstPersonLeftElbowHintLocal.X, Is.InRange(-0.32f, -0.15f));

            Float3 hip = FirstPersonViewModelRigDomain.InterpolateWeaponAnchorPosition(
                FirstPersonViewModelRigDomain.PistolAnchorProfile, 0f);
            Float3 ads = FirstPersonViewModelRigDomain.InterpolateWeaponAnchorPosition(
                FirstPersonViewModelRigDomain.PistolAnchorProfile, 1f);

            Assert.That(hip, Is.EqualTo(FirstPersonViewModelRigDomain.PistolAnchorProfile.HipLocalPosition));
            Assert.That(ads, Is.EqualTo(FirstPersonViewModelRigDomain.PistolAnchorProfile.AdsLocalPosition));
        }

        [Test]
        public void ThirdPersonElbowHints_MatchTuckedTacticalStance()
        {
            Assert.That(TacticalRigKinematicsDomain.StandingRightElbowHintLocal.X, Is.EqualTo(0.32f).Within(0.001f));
            Assert.That(TacticalRigKinematicsDomain.StandingRightElbowHintLocal.Y, Is.EqualTo(1.08f).Within(0.001f));
            Assert.That(TacticalRigKinematicsDomain.StandingRightElbowHintLocal.Z, Is.EqualTo(0.14f).Within(0.001f));

            Assert.That(TacticalRigKinematicsDomain.StandingLeftElbowHintLocal.X, Is.EqualTo(-0.30f).Within(0.001f));
            Assert.That(TacticalRigKinematicsDomain.StandingLeftElbowHintLocal.Y, Is.EqualTo(1.08f).Within(0.001f));
            Assert.That(TacticalRigKinematicsDomain.StandingLeftElbowHintLocal.Z, Is.EqualTo(0.20f).Within(0.001f));
        }
    }
}
