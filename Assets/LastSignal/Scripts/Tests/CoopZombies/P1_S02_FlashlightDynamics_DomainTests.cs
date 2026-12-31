using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class P1_S02_FlashlightDynamics_DomainTests
    {
        [Test]
        public void ResolveLagAndDeviation_TightensInAds_AndUsesRemoteBudgetForCoop()
        {
            Assert.Greater(TacticalFlashlightDynamicsState.AdsLagRate, TacticalFlashlightDynamicsState.HipLagRate);
            Assert.Less(TacticalFlashlightDynamicsState.AdsMaxDeviationDegrees, TacticalFlashlightDynamicsState.HipMaxDeviationDegrees);

            float hipLag = TacticalFlashlightDynamicsState.ResolveEffectiveLagRate(0f, isRemotePlayer: false);
            float adsLag = TacticalFlashlightDynamicsState.ResolveEffectiveLagRate(1f, isRemotePlayer: false);
            float remoteLag = TacticalFlashlightDynamicsState.ResolveEffectiveLagRate(1f, isRemotePlayer: true);

            Assert.AreEqual(TacticalFlashlightDynamicsState.HipLagRate, hipLag, 0.0001f);
            Assert.AreEqual(TacticalFlashlightDynamicsState.AdsLagRate, adsLag, 0.0001f);
            Assert.AreEqual(TacticalFlashlightDynamicsState.RemoteLagRate, remoteLag, 0.0001f);
            Assert.Greater(adsLag, hipLag);

            float hipDev = TacticalFlashlightDynamicsState.ResolveMaxDeviationDegrees(0f, isRemotePlayer: false);
            float adsDev = TacticalFlashlightDynamicsState.ResolveMaxDeviationDegrees(1f, isRemotePlayer: false);
            float remoteDev = TacticalFlashlightDynamicsState.ResolveMaxDeviationDegrees(0f, isRemotePlayer: true);

            Assert.AreEqual(TacticalFlashlightDynamicsState.HipMaxDeviationDegrees, hipDev, 0.0001f);
            Assert.AreEqual(TacticalFlashlightDynamicsState.AdsMaxDeviationDegrees, adsDev, 0.0001f);
            Assert.AreEqual(TacticalFlashlightDynamicsState.RemoteMaxDeviationDegrees, remoteDev, 0.0001f);
            Assert.Less(adsDev, hipDev);
        }

        [Test]
        public void ComputeSlerpAlpha_IsFrameRateIndependent_AndSanitizesBadDt()
        {
            float a16 = TacticalFlashlightDynamicsState.ComputeSlerpAlpha(0.016f, TacticalFlashlightDynamicsState.HipLagRate);
            float a32 = TacticalFlashlightDynamicsState.ComputeSlerpAlpha(0.032f, TacticalFlashlightDynamicsState.HipLagRate);
            float twoStep16 = 1f - (1f - a16) * (1f - a16);

            Assert.AreEqual(a32, twoStep16, 0.001f);
            Assert.AreEqual(0f, TacticalFlashlightDynamicsState.ComputeSlerpAlpha(float.NaN, 14.5f), 0.0001f);
            Assert.AreEqual(0f, TacticalFlashlightDynamicsState.ComputeSlerpAlpha(float.PositiveInfinity, 14.5f), 0.0001f);
            Assert.AreEqual(0f, TacticalFlashlightDynamicsState.ComputeSlerpAlpha(0f, 14.5f), 0.0001f);
            Assert.AreEqual(0f, TacticalFlashlightDynamicsState.ComputeSlerpAlpha(-1f, 14.5f), 0.0001f);
        }

        [Test]
        public void RecoilKick_ClampsToMaxBounds_RespectsReducedMotion_AndDecaysToZero()
        {
            var state = new TacticalFlashlightDynamicsState();
            state.Reset();

            state.TriggerRecoilKick(-20f, 10f, reducedMotion: false);
            Assert.AreEqual(-TacticalFlashlightDynamicsState.MaxRecoilPitchDegrees, state.RecoilPitchDegrees, 0.0001f);
            Assert.AreEqual(TacticalFlashlightDynamicsState.MaxRecoilYawDegrees, state.RecoilYawDegrees, 0.0001f);

            state.Reset();
            state.TriggerRecoilKick(-1.0f, 0.4f, reducedMotion: true);
            Assert.AreEqual(-0.25f, state.RecoilPitchDegrees, 0.0001f);
            Assert.AreEqual(0.10f, state.RecoilYawDegrees, 0.0001f);

            state.Reset();
            state.TriggerRecoilKick(-2.0f, 0.8f, reducedMotion: false);
            for (int i = 0; i < 9; i++)
                state.StepAndEvaluateOffsets(0.05f, adsAmount01: 0f, normalizedMoveSpeed01: 0f, reducedMotion: true);

            Assert.AreEqual(0f, state.RecoilPitchDegrees, 0.0001f);
            Assert.AreEqual(0f, state.RecoilYawDegrees, 0.0001f);
        }

        [Test]
        public void SwayEvaluation_ScalesWithMovement_DampensInAds_AndZeroesInReducedMotion()
        {
            float idlePeak = MeasurePeakSway(adsAmount01: 0f, moveSpeed01: 0f, reducedMotion: false);
            float walkPeak = MeasurePeakSway(adsAmount01: 0f, moveSpeed01: 1f, reducedMotion: false);
            float adsWalkPeak = MeasurePeakSway(adsAmount01: 1f, moveSpeed01: 1f, reducedMotion: false);
            float reducedPeak = MeasurePeakSway(adsAmount01: 0f, moveSpeed01: 1f, reducedMotion: true);

            Assert.Greater(idlePeak, 0f);
            Assert.LessOrEqual(idlePeak, 0.145f);
            Assert.Greater(walkPeak, idlePeak * 2f);
            Assert.Less(adsWalkPeak, walkPeak * 0.25f);
            Assert.AreEqual(0f, reducedPeak, 0.00001f);
        }

        private static float MeasurePeakSway(float adsAmount01, float moveSpeed01, bool reducedMotion)
        {
            var state = new TacticalFlashlightDynamicsState();
            state.Reset();

            float peak = 0f;
            for (int i = 0; i < 60; i++)
            {
                FlashlightSwayAngles angles = state.StepAndEvaluateOffsets(0.016f, adsAmount01, moveSpeed01, reducedMotion);
                float magnitude = (float)Math.Sqrt(angles.PitchDegrees * angles.PitchDegrees + angles.YawDegrees * angles.YawDegrees);
                if (magnitude > peak)
                    peak = magnitude;
            }
            return peak;
        }
    }
}
