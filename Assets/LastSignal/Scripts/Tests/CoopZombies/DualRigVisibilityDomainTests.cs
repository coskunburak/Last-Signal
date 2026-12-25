using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class DualRigVisibilityDomainTests
    {
        [Test]
        public void TruthMatrix_LocalFirstPerson_EnforcesFpOnAndTpLocalHiddenShadowsOnly()
        {
            DualRigVisibilityPlan lit = DualRigVisibilityDomain.Resolve(
                isLocalOwner: true,
                isThirdPersonDebugActive: false,
                isDeadOrSpectating: false,
                isFlashlightEnabled: true);

            Assert.That(lit.FpRigActive, Is.True);
            Assert.That(lit.FpShadowPolicy, Is.EqualTo(RigShadowPolicy.Off));
            Assert.That(lit.TpRigActive, Is.True);
            Assert.That(lit.TpUseLocalHiddenLayer, Is.True);
            Assert.That(lit.TpShadowPolicy, Is.EqualTo(RigShadowPolicy.ShadowsOnly));
            Assert.That(lit.ActiveFlashlightSource, Is.EqualTo(FlashlightSocketSource.FirstPersonMuzzle));
            Assert.That(lit.FpConeMeshActive, Is.True);
            Assert.That(lit.TpConeMeshActive, Is.False);
            Assert.That(DualRigVisibilityDomain.ResolveLocalShadowBackOffsetMeters(in lit), Is.EqualTo(DualRigVisibilityDomain.LocalShadowBackOffsetMeters).Within(0.0001f));

            DualRigVisibilityPlan unlit = DualRigVisibilityDomain.Resolve(true, false, false, false);
            Assert.That(unlit.ActiveFlashlightSource, Is.EqualTo(FlashlightSocketSource.None));
            Assert.That(unlit.FpConeMeshActive, Is.False);
            Assert.That(unlit.TpConeMeshActive, Is.False);
        }

        [Test]
        public void TruthMatrix_LocalThirdPersonDebug_And_RemoteThirdPerson_HideFpAndRouteFlashlightToTpMuzzle()
        {
            DualRigVisibilityPlan debugLit = DualRigVisibilityDomain.Resolve(
                isLocalOwner: true,
                isThirdPersonDebugActive: true,
                isDeadOrSpectating: false,
                isFlashlightEnabled: true);

            Assert.That(debugLit.FpRigActive, Is.False);
            Assert.That(debugLit.FpShadowPolicy, Is.EqualTo(RigShadowPolicy.Off));
            Assert.That(debugLit.TpRigActive, Is.True);
            Assert.That(debugLit.TpUseLocalHiddenLayer, Is.False);
            Assert.That(debugLit.TpShadowPolicy, Is.EqualTo(RigShadowPolicy.On));
            Assert.That(debugLit.ActiveFlashlightSource, Is.EqualTo(FlashlightSocketSource.ThirdPersonWeaponMuzzle));
            Assert.That(debugLit.FpConeMeshActive, Is.False);
            Assert.That(debugLit.TpConeMeshActive, Is.True);
            Assert.That(DualRigVisibilityDomain.ResolveLocalShadowBackOffsetMeters(in debugLit), Is.EqualTo(0f).Within(0.0001f));

            DualRigVisibilityPlan remoteLit = DualRigVisibilityDomain.Resolve(
                isLocalOwner: false,
                isThirdPersonDebugActive: false,
                isDeadOrSpectating: false,
                isFlashlightEnabled: true);

            Assert.That(remoteLit, Is.EqualTo(debugLit));

            DualRigVisibilityPlan remoteUnlit = DualRigVisibilityDomain.Resolve(false, false, false, false);
            Assert.That(remoteUnlit.ActiveFlashlightSource, Is.EqualTo(FlashlightSocketSource.None));
            Assert.That(remoteUnlit.FpConeMeshActive, Is.False);
            Assert.That(remoteUnlit.TpConeMeshActive, Is.False);
        }

        [Test]
        public void TruthMatrix_DeadOrSpectating_DisablesFpAndFlashlightAndShowsTpBodyOnDefault()
        {
            DualRigVisibilityPlan dead = DualRigVisibilityDomain.Resolve(
                isLocalOwner: true,
                isThirdPersonDebugActive: false,
                isDeadOrSpectating: true,
                isFlashlightEnabled: true);

            Assert.That(dead.FpRigActive, Is.False);
            Assert.That(dead.FpShadowPolicy, Is.EqualTo(RigShadowPolicy.Off));
            Assert.That(dead.TpRigActive, Is.True);
            Assert.That(dead.TpUseLocalHiddenLayer, Is.False);
            Assert.That(dead.TpShadowPolicy, Is.EqualTo(RigShadowPolicy.On));
            Assert.That(dead.ActiveFlashlightSource, Is.EqualTo(FlashlightSocketSource.None));
            Assert.That(dead.FpConeMeshActive, Is.False);
            Assert.That(dead.TpConeMeshActive, Is.False);
            Assert.That(DualRigVisibilityDomain.ResolveLocalShadowBackOffsetMeters(in dead), Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void ExhaustiveTruthMatrix_FpAndTpConesAreNeverBothActive()
        {
            for (int mask = 0; mask < 16; mask++)
            {
                bool isOwner = (mask & 1) != 0;
                bool isDebug = (mask & 2) != 0;
                bool isDead = (mask & 4) != 0;
                bool isFlash = (mask & 8) != 0;

                DualRigVisibilityPlan plan = DualRigVisibilityDomain.Resolve(isOwner, isDebug, isDead, isFlash);
                Assert.That(plan.FpConeMeshActive && plan.TpConeMeshActive, Is.False,
                    $"Both volumetric cones active simultaneously for mask={mask}.");

                if (!isFlash)
                {
                    Assert.That(plan.FpConeMeshActive, Is.False);
                    Assert.That(plan.TpConeMeshActive, Is.False);
                    Assert.That(plan.ActiveFlashlightSource, Is.EqualTo(FlashlightSocketSource.None));
                }
            }
        }

        [Test]
        public void ComputeDistributedPitch_SumsTo100PercentOfClampedPitchAndGuardsNaN()
        {
            TacticalAimPoseConfig cfg = TacticalAimPoseConfig.DefaultSyntyStarter;

            DualRigVisibilityDomain.ComputeDistributedPitch(60f, in cfg, out float s60, out float c60, out float h60);
            Assert.That(s60, Is.EqualTo(18f).Within(0.001f));
            Assert.That(c60, Is.EqualTo(24f).Within(0.001f));
            Assert.That(h60, Is.EqualTo(18f).Within(0.001f));
            Assert.That(s60 + c60 + h60, Is.EqualTo(60f).Within(0.001f));

            DualRigVisibilityDomain.ComputeDistributedPitch(120f, in cfg, out float sMax, out float cMax, out float hMax);
            Assert.That(sMax + cMax + hMax, Is.EqualTo(75f).Within(0.001f));

            DualRigVisibilityDomain.ComputeDistributedPitch(-120f, in cfg, out float sMin, out float cMin, out float hMin);
            Assert.That(sMin + cMin + hMin, Is.EqualTo(-75f).Within(0.001f));

            DualRigVisibilityDomain.ComputeDistributedPitch(float.NaN, in cfg, out float sNan, out float cNan, out float hNan);
            Assert.That(sNan, Is.EqualTo(0f));
            Assert.That(cNan, Is.EqualTo(0f));
            Assert.That(hNan, Is.EqualTo(0f));
        }

        [Test]
        public void ComputeTacticalWeaponLocalTarget_ElevatesShoulderHeightAndTightensOnAds()
        {
            TacticalAimPoseConfig cfg = TacticalAimPoseConfig.DefaultSyntyStarter;

            Float3 standHip = DualRigVisibilityDomain.ComputeTacticalWeaponLocalTarget(0f, 0f, 0f, in cfg);
            Float3 standAds = DualRigVisibilityDomain.ComputeTacticalWeaponLocalTarget(0f, 1f, 0f, in cfg);
            Float3 crouchHip = DualRigVisibilityDomain.ComputeTacticalWeaponLocalTarget(1f, 0f, 0f, in cfg);
            Float3 aimUp = DualRigVisibilityDomain.ComputeTacticalWeaponLocalTarget(0f, 0f, -45f, in cfg);

            Assert.That(standHip.Y, Is.EqualTo(cfg.StandingShoulderHeight).Within(0.001f));
            Assert.That(crouchHip.Y, Is.EqualTo(cfg.CrouchShoulderHeight).Within(0.001f));
            Assert.That(standAds.X, Is.LessThan(standHip.X));
            Assert.That(aimUp.Y, Is.GreaterThan(standHip.Y + 0.25f));

            Float3 nanSafe = DualRigVisibilityDomain.ComputeTacticalWeaponLocalTarget(float.NaN, float.PositiveInfinity, float.NegativeInfinity, in cfg);
            Assert.That(nanSafe.IsFinite, Is.True);
        }
    }
}
