using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class VisceralBloodPersistenceDomainTests
    {
        [Test]
        public void EvaluateHoldFadeAlpha_HoldsFull_ThenDecaysSmoothly_AndGuardsInvalidInputs()
        {
            const float holdSec = 20.0f;
            const float fadeSec = 5.0f;

            Assert.That(VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(0f, holdSec, fadeSec), Is.EqualTo(1.0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(10.0f, holdSec, fadeSec), Is.EqualTo(1.0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(20.0f, holdSec, fadeSec), Is.EqualTo(1.0f));

            float midFade = VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(22.5f, holdSec, fadeSec);
            float lateFade = VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(24.0f, holdSec, fadeSec);
            Assert.That(midFade, Is.InRange(0.20f, 0.30f)); // (1 - 0.5)^2 = 0.25
            Assert.That(lateFade, Is.LessThan(midFade));
            Assert.That(lateFade, Is.GreaterThan(0f));

            Assert.That(VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(25.0f, holdSec, fadeSec), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(35.0f, holdSec, fadeSec), Is.EqualTo(0f));

            // Invalid/edge guards
            Assert.That(VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(-1.0f, holdSec, fadeSec), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(float.NaN, holdSec, fadeSec), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(float.PositiveInfinity, holdSec, fadeSec), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.ClampDt(float.NaN), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.ClampDt(2.0f), Is.EqualTo(VisceralBloodPersistenceDomain.MaxStepDtSec));
        }

        [Test]
        public void EvaluateImpactSnapScale_StartsCompact_SettlesSmoothlyAt1WithoutOvershoot_AndGuardsInvalidInputs()
        {
            Assert.That(VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(0f), Is.EqualTo(0.90f).Within(0.001f));
            float midSnap = VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(VisceralBloodPersistenceDomain.ImpactSnapDurationSec * 0.5f);
            Assert.That(midSnap, Is.GreaterThan(0.90f));
            Assert.That(midSnap, Is.LessThanOrEqualTo(1.0001f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(VisceralBloodPersistenceDomain.ImpactSnapDurationSec), Is.EqualTo(1.0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(1.5f), Is.EqualTo(1.0f));

            Assert.That(VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(-0.1f), Is.EqualTo(1.0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(float.NaN), Is.EqualTo(1.0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(float.PositiveInfinity), Is.EqualTo(1.0f));
        }

        [Test]
        public void EvaluateMovementDissipationMultiplier_ScalesWithTurnAndMoveSpeed_AndGuardsInvalidInputs()
        {
            Assert.That(VisceralBloodPersistenceDomain.EvaluateMovementDissipationMultiplier(0f, 0f), Is.EqualTo(1.0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateMovementDissipationMultiplier(-40f, -2f), Is.EqualTo(1.0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateMovementDissipationMultiplier(float.NaN, float.PositiveInfinity), Is.EqualTo(1.0f));

            float turning = VisceralBloodPersistenceDomain.EvaluateMovementDissipationMultiplier(140f, 0f);
            float sprintingAndTurning = VisceralBloodPersistenceDomain.EvaluateMovementDissipationMultiplier(180f, 6f);
            Assert.That(turning, Is.GreaterThan(1.25f));
            Assert.That(sprintingAndTurning, Is.EqualTo(1.85f).Within(0.001f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateMovementDissipationMultiplier(999f, 50f), Is.EqualTo(1.85f).Within(0.001f));
        }

        [Test]
        public void StepLensInertiaOffset_LagsOppositeCameraTurn_ClampsToMax_DecaysToZero_AndGuardsNaN()
        {
            LensInertiaOffset2D turnRight = VisceralBloodPersistenceDomain.StepLensInertiaOffset(0f, 0f, yawDeltaDeg: 10f, pitchDeltaDeg: -6f, dt: 0.016f);
            Assert.That(turnRight.X, Is.LessThan(0f));
            Assert.That(turnRight.Y, Is.LessThan(0f));

            LensInertiaOffset2D clamped = VisceralBloodPersistenceDomain.StepLensInertiaOffset(0f, 0f, yawDeltaDeg: 180f, pitchDeltaDeg: 180f, dt: 0.016f);
            float mag = System.MathF.Sqrt(clamped.X * clamped.X + clamped.Y * clamped.Y);
            Assert.That(mag, Is.EqualTo(VisceralBloodPersistenceDomain.MaxLensInertiaOffsetPx).Within(0.01f));

            // Settles cleanly back toward zero when camera is stationary
            LensInertiaOffset2D settled = clamped;
            for (int i = 0; i < 30; i++)
                settled = VisceralBloodPersistenceDomain.StepLensInertiaOffset(settled.X, settled.Y, yawDeltaDeg: 0f, pitchDeltaDeg: 0f, dt: 0.05f);
            Assert.That(System.MathF.Abs(settled.X), Is.LessThan(0.01f));
            Assert.That(System.MathF.Abs(settled.Y), Is.LessThan(0.01f));

            LensInertiaOffset2D safe = VisceralBloodPersistenceDomain.StepLensInertiaOffset(float.NaN, float.PositiveInfinity, float.NaN, float.NaN, 0.016f);
            Assert.That(safe.X, Is.EqualTo(0f));
            Assert.That(safe.Y, Is.EqualTo(0f));
        }

        [Test]
        public void EvaluateBlackOpsDryDissolve01_SettlesThenEvaporatesOrganically_AndGuardsInvalidInputs()
        {
            const float holdSec = 1.8f;
            const float fadeSec = 1.6f;

            Assert.That(VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(0f, holdSec, fadeSec), Is.EqualTo(0f));
            float midHold = VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(0.9f, holdSec, fadeSec);
            Assert.That(midHold, Is.InRange(0.05f, 0.07f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(holdSec, holdSec, fadeSec), Is.EqualTo(0.12f).Within(0.001f));

            float midFade = VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(holdSec + fadeSec * 0.5f, holdSec, fadeSec);
            float lateFade = VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(holdSec + fadeSec * 0.85f, holdSec, fadeSec);
            Assert.That(midFade, Is.InRange(0.50f, 0.62f));
            Assert.That(lateFade, Is.GreaterThan(midFade));
            Assert.That(lateFade, Is.LessThan(1.0f));

            Assert.That(VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(holdSec + fadeSec, holdSec, fadeSec), Is.EqualTo(1.0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(holdSec + fadeSec + 2.0f, holdSec, fadeSec), Is.EqualTo(1.0f));

            Assert.That(VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(-0.5f, holdSec, fadeSec), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(float.NaN, holdSec, fadeSec), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(float.PositiveInfinity, holdSec, fadeSec), Is.EqualTo(0f));
        }

        [Test]
        public void ComputeCameraGlintDirection_ReturnsNormalizedVector_RespondsToCameraRotation_AndGuardsNaN()
        {
            LensGlintVector g0 = VisceralBloodPersistenceDomain.ComputeCameraGlintDirection(0f, 0f);
            LensGlintVector gTurned = VisceralBloodPersistenceDomain.ComputeCameraGlintDirection(75f, -30f);

            float lenSq0 = g0.X * g0.X + g0.Y * g0.Y + g0.Z * g0.Z;
            float lenSqTurned = gTurned.X * gTurned.X + gTurned.Y * gTurned.Y + gTurned.Z * gTurned.Z;
            Assert.That(lenSq0, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(lenSqTurned, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(g0.Z, Is.GreaterThan(0.30f));
            Assert.That(gTurned.Z, Is.GreaterThan(0.30f));
            Assert.That(gTurned.X, Is.Not.EqualTo(g0.X).Within(0.05f));
            Assert.That(gTurned.Y, Is.Not.EqualTo(g0.Y).Within(0.05f));

            LensGlintVector gNaN = VisceralBloodPersistenceDomain.ComputeCameraGlintDirection(float.NaN, float.PositiveInfinity);
            float lenSqNaN = gNaN.X * gNaN.X + gNaN.Y * gNaN.Y + gNaN.Z * gNaN.Z;
            Assert.That(lenSqNaN, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void EvaluateLensDripOffsetPx_StartsAtZero_IncreasesMonotonically_AndScalesWithSpeed()
        {
            Assert.That(VisceralBloodPersistenceDomain.EvaluateLensDripOffsetPx(0f, 20f), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateLensDripOffsetPx(-1f, 20f), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateLensDripOffsetPx(float.NaN, 20f), Is.EqualTo(0f));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateLensDripOffsetPx(1f, float.NaN), Is.EqualTo(0f));

            float prev = 0f;
            for (int i = 1; i <= 20; i++)
            {
                float t = i * 0.25f;
                float drip = VisceralBloodPersistenceDomain.EvaluateLensDripOffsetPx(t, 24.0f);
                Assert.That(drip, Is.GreaterThan(prev));
                prev = drip;
            }

            float slow = VisceralBloodPersistenceDomain.EvaluateLensDripOffsetPx(2.0f, 14.0f);
            float fast = VisceralBloodPersistenceDomain.EvaluateLensDripOffsetPx(2.0f, 30.0f);
            Assert.That(fast, Is.GreaterThan(slow));
        }

        [Test]
        public void EvaluateLensSplatter_EnforcesCloseProximityCutoffs_ZeroPeripheralRim_AndZeroPlayerDamaged()
        {
            LensBloodSplatterPlan pbExp = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.HeadPopExplosion, 1.0f, reducedGore: false);
            LensBloodSplatterPlan closeExp = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.HeadPopExplosion, 1.8f, reducedGore: false);
            LensBloodSplatterPlan beyondExp = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.ExplosiveOverkill, 2.3f, reducedGore: false);
            LensBloodSplatterPlan farExp = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.HeadPopExplosion, 5.0f, reducedGore: false);

            Assert.That(pbExp.DropletCount, Is.EqualTo(6));
            Assert.That(closeExp.DropletCount, Is.EqualTo(3));
            Assert.That(beyondExp.DropletCount, Is.EqualTo(0));
            Assert.That(farExp.DropletCount, Is.EqualTo(0));
            Assert.That(pbExp.Intensity, Is.GreaterThan(closeExp.Intensity));
            Assert.That(pbExp.HoldDurationSec, Is.GreaterThanOrEqualTo(VisceralBloodPersistenceDomain.HeavyLensHoldSec));

            LensBloodSplatterPlan pbKill = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.StandardKill, 1.0f, reducedGore: false);
            LensBloodSplatterPlan closeKill = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.StandardKill, 1.8f, reducedGore: false);
            LensBloodSplatterPlan farKill = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.StandardKill, 2.3f, reducedGore: false);
            Assert.That(pbKill.DropletCount, Is.EqualTo(4));
            Assert.That(closeKill.DropletCount, Is.EqualTo(2));
            Assert.That(farKill.DropletCount, Is.EqualTo(0));

            LensBloodSplatterPlan melee = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.MeleeImpact, 1.0f, reducedGore: false);
            LensBloodSplatterPlan farMelee = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.MeleeImpact, 2.5f, reducedGore: false);
            Assert.That(melee.DropletCount, Is.EqualTo(5));
            Assert.That(farMelee.DropletCount, Is.EqualTo(0));

            // Non-lethal hits, headshots, and PlayerDamaged must NEVER splash camera lens blood (even point-blank)
            LensBloodSplatterPlan pbHit = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.Hit, 1.0f, reducedGore: false);
            LensBloodSplatterPlan pbHeadshot = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.Headshot, 1.0f, reducedGore: false);
            LensBloodSplatterPlan dmg = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.PlayerDamaged, 0.5f, reducedGore: false);
            Assert.That(pbHit.DropletCount, Is.EqualTo(0));
            Assert.That(pbHeadshot.DropletCount, Is.EqualTo(0));
            Assert.That(dmg.DropletCount, Is.EqualTo(0));
            Assert.That(dmg.Intensity, Is.EqualTo(0f));

            // Zero red screen-edge vignette on every event kind
            Assert.That(pbExp.PeripheralRimAlpha, Is.EqualTo(0f));
            Assert.That(closeExp.PeripheralRimAlpha, Is.EqualTo(0f));
            Assert.That(pbKill.PeripheralRimAlpha, Is.EqualTo(0f));
            Assert.That(melee.PeripheralRimAlpha, Is.EqualTo(0f));
            Assert.That(pbHit.PeripheralRimAlpha, Is.EqualTo(0f));
            Assert.That(dmg.PeripheralRimAlpha, Is.EqualTo(0f));

            // Reduced Gore zeroes every event
            Assert.That(VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.HeadPopExplosion, 1.0f, reducedGore: true).DropletCount, Is.EqualTo(0));
            Assert.That(VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                BloodSplatterEventKind.StandardKill, float.NaN, reducedGore: false).DropletCount, Is.EqualTo(0));
        }

        [Test]
        public void EvaluateFloorPersistence_ScalesByEventSeverity_AndRespectsReducedGore()
        {
            FloorBloodPersistencePlan explosive = VisceralBloodPersistenceDomain.EvaluateFloorPersistence(
                BloodSplatterEventKind.ExplosiveOverkill, reducedGore: false);
            FloorBloodPersistencePlan limb = VisceralBloodPersistenceDomain.EvaluateFloorPersistence(
                BloodSplatterEventKind.LimbSever, reducedGore: false);
            FloorBloodPersistencePlan standard = VisceralBloodPersistenceDomain.EvaluateFloorPersistence(
                BloodSplatterEventKind.StandardKill, reducedGore: false);
            FloorBloodPersistencePlan hit = VisceralBloodPersistenceDomain.EvaluateFloorPersistence(
                BloodSplatterEventKind.Hit, reducedGore: false);

            Assert.That(explosive.HoldDurationSec, Is.GreaterThanOrEqualTo(limb.HoldDurationSec));
            Assert.That(limb.HoldDurationSec, Is.GreaterThanOrEqualTo(standard.HoldDurationSec));
            Assert.That(standard.HoldDurationSec, Is.GreaterThanOrEqualTo(hit.HoldDurationSec));

            Assert.That(explosive.MaxRadiusM, Is.GreaterThan(limb.MaxRadiusM));
            Assert.That(limb.MaxRadiusM, Is.GreaterThan(standard.MaxRadiusM));
            Assert.That(standard.MaxRadiusM, Is.GreaterThan(hit.MaxRadiusM));
            Assert.That(explosive.DripSubSplatterCount, Is.GreaterThanOrEqualTo(4));

            FloorBloodPersistencePlan reduced = VisceralBloodPersistenceDomain.EvaluateFloorPersistence(
                BloodSplatterEventKind.ExplosiveOverkill, reducedGore: true);
            Assert.That(reduced.HoldDurationSec, Is.EqualTo(0f));
            Assert.That(reduced.TotalDurationSec, Is.EqualTo(0f));
            Assert.That(reduced.DripSubSplatterCount, Is.EqualTo(0));
        }
    }
}
