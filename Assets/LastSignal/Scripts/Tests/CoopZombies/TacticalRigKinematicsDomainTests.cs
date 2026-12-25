using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class TacticalRigKinematicsDomainTests
    {
        [Test]
        public void ClampPitchDeg_ClampsToMinus70Plus70_AndSanitizesNaNAndInfinity()
        {
            Assert.That(TacticalRigKinematicsDomain.ClampPitchDeg(-120f), Is.EqualTo(-70f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.ClampPitchDeg(145f), Is.EqualTo(70f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.ClampPitchDeg(32.5f), Is.EqualTo(32.5f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.ClampPitchDeg(float.NaN), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.ClampPitchDeg(float.PositiveInfinity), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.ClampPitchDeg(float.NegativeInfinity), Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void ComputeAimTargetWorldPosition_Maintains10MeterLookahead_WithoutNaN()
        {
            var shoulder = new Float3(1.5f, 1.42f, -3.0f);
            var forward = new Float3(0f, 0f, 1f);

            float[] testPitches = { -90f, -70f, -25f, 0f, 35f, 70f, 95f, float.NaN };
            for (int i = 0; i < testPitches.Length; i++)
            {
                Float3 aimTarget = TacticalRigKinematicsDomain.ComputeAimTargetWorldPosition(
                    shoulder,
                    forward,
                    testPitches[i],
                    TacticalRigKinematicsDomain.AimLookaheadMeters);

                Assert.That(aimTarget.IsFinite, Is.True);
                Float3 delta = aimTarget - shoulder;
                Assert.That(delta.Magnitude, Is.EqualTo(TacticalRigKinematicsDomain.AimLookaheadMeters).Within(0.001f));
            }

            // Degenerate zero/NaN inputs remain finite at 10m lookahead
            Float3 degenerateTarget = TacticalRigKinematicsDomain.ComputeAimTargetWorldPosition(
                new Float3(float.NaN, 1f, float.PositiveInfinity),
                new Float3(0f, 0f, 0f),
                float.NaN);
            Assert.That(degenerateTarget.IsFinite, Is.True);
            Assert.That(degenerateTarget.Z, Is.EqualTo(10f).Within(0.001f));
        }

        [Test]
        public void WeaponAimPivot_SmoothlyInterpolatesHighReadyToAdsAndCrouch_WithinDtCap()
        {
            var state = default(TacticalRigKinematicsState);
            state.Reset(WeaponGripStyle.Pistol);

            Assert.That(state.CurrentPivotLocalOffset.X, Is.EqualTo(TacticalRigKinematicsDomain.PistolHighReadyOffset.X).Within(0.0001f));
            Assert.That(state.CurrentPivotLocalOffset.Y, Is.EqualTo(TacticalRigKinematicsDomain.PistolHighReadyOffset.Y).Within(0.0001f));
            Assert.That(state.CurrentPivotLocalOffset.Z, Is.EqualTo(TacticalRigKinematicsDomain.PistolHighReadyOffset.Z).Within(0.0001f));

            Assert.That(TacticalRigKinematicsDomain.PistolHighReadyOffset.X, Is.EqualTo(0.11f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.PistolHighReadyOffset.Y, Is.EqualTo(1.32f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.PistolHighReadyOffset.Z, Is.EqualTo(0.44f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.CrouchPivotOffsetDelta.Y, Is.EqualTo(-0.42f).Within(0.0001f));

            var shoulder = new Float3(0f, 1.30f, 0f);
            var forward = new Float3(0f, 0f, 1f);

            // Large single-frame dt spike (> 0.05s) must be clamped to 0.05s (no instant teleport)
            TacticalRigKinematicsResult spiked = TacticalRigKinematicsDomain.Step(
                ref state,
                shoulder,
                forward,
                0f,
                WeaponGripStyle.Pistol,
                adsWeight01: 1f,
                crouchWeight01: 0f,
                isReloading: false,
                isMeleeShoving: false,
                isDowned: false,
                dt: 5.0f);

            Assert.That(spiked.WeaponPivotLocalOffset.X, Is.LessThan(TacticalRigKinematicsDomain.PistolHighReadyOffset.X));
            Assert.That(spiked.WeaponPivotLocalOffset.X, Is.GreaterThan(TacticalRigKinematicsDomain.PistolAdsOffset.X));

            // Converge over 40 steps at 0.02s toward Pistol ADS + Crouch
            TacticalRigKinematicsResult final = spiked;
            for (int i = 0; i < 40; i++)
            {
                final = TacticalRigKinematicsDomain.Step(
                    ref state,
                    shoulder,
                    forward,
                    15f,
                    WeaponGripStyle.Pistol,
                    adsWeight01: 1f,
                    crouchWeight01: 1f,
                    isReloading: false,
                    isMeleeShoving: false,
                    isDowned: false,
                    dt: 0.02f);
            }

            Float3 expectedTarget = TacticalRigKinematicsDomain.ComputeTargetPivotLocalOffset(
                WeaponGripStyle.Pistol,
                adsWeight01: 1f,
                crouchWeight01: 1f);
            Assert.That(final.WeaponPivotLocalOffset.X, Is.EqualTo(expectedTarget.X).Within(0.002f));
            Assert.That(final.WeaponPivotLocalOffset.Y, Is.EqualTo(expectedTarget.Y).Within(0.002f));
            Assert.That(final.WeaponPivotLocalOffset.Z, Is.EqualTo(expectedTarget.Z).Within(0.002f));
        }

        [Test]
        public void LeftHandIkWeight_RampsToZeroOver012Seconds_OnReloadMeleeOrDowned()
        {
            float weight = 1f;

            // Halfway through 0.12s ramp -> ~0.5
            weight = TacticalRigKinematicsDomain.StepLeftHandIkWeight(weight, isReloading: true, isMeleeShoving: false, isDowned: false, dt: 0.05f);
            Assert.That(weight, Is.EqualTo(1f - 0.05f / 0.12f).Within(0.001f));

            // Finish ramp
            weight = TacticalRigKinematicsDomain.StepLeftHandIkWeight(weight, isReloading: true, isMeleeShoving: false, isDowned: false, dt: 0.05f);
            weight = TacticalRigKinematicsDomain.StepLeftHandIkWeight(weight, isReloading: true, isMeleeShoving: false, isDowned: false, dt: 0.02f);
            Assert.That(weight, Is.EqualTo(0f).Within(0.0001f));

            // Recover back to 1.0 when clear
            for (int i = 0; i < 4; i++)
                weight = TacticalRigKinematicsDomain.StepLeftHandIkWeight(weight, isReloading: false, isMeleeShoving: false, isDowned: false, dt: 0.03f);
            Assert.That(weight, Is.EqualTo(1f).Within(0.0001f));

            // Melee shove and downed also drive weight to 0
            float meleeWeight = 1f;
            for (int i = 0; i < 3; i++)
                meleeWeight = TacticalRigKinematicsDomain.StepLeftHandIkWeight(meleeWeight, false, isMeleeShoving: true, false, 0.04f);
            Assert.That(meleeWeight, Is.EqualTo(0f).Within(0.0001f));

            float downedWeight = 1f;
            for (int i = 0; i < 3; i++)
                downedWeight = TacticalRigKinematicsDomain.StepLeftHandIkWeight(downedWeight, false, false, isDowned: true, 0.04f);
            Assert.That(downedWeight, Is.EqualTo(0f).Within(0.0001f));
        }

        [Test]
        public void OwnershipAndWeightsAndGripStyles_MatchSChar07Contracts()
        {
            // Solo (!isNetworkListening) is ALWAYS local owner regardless of IsOwner flag
            Assert.That(TacticalRigKinematicsDomain.ResolveIsLocalOwner(isNetworkListening: false, isNetworkOwner: false), Is.True);
            Assert.That(TacticalRigKinematicsDomain.ResolveIsLocalOwner(isNetworkListening: false, isNetworkOwner: true), Is.True);
            // NGO listening requires IsOwner == true
            Assert.That(TacticalRigKinematicsDomain.ResolveIsLocalOwner(isNetworkListening: true, isNetworkOwner: true), Is.True);
            Assert.That(TacticalRigKinematicsDomain.ResolveIsLocalOwner(isNetworkListening: true, isNetworkOwner: false), Is.False);

            // MultiAimConstraint balanced weights (0.18 + 0.30 + 0.30 == 0.78)
            Assert.That(TacticalRigKinematicsDomain.DefaultAimWeights.SpineWeight, Is.EqualTo(0.18f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.DefaultAimWeights.ChestWeight, Is.EqualTo(0.30f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.DefaultAimWeights.HeadWeight, Is.EqualTo(0.30f).Within(0.0001f));
            Assert.That(TacticalRigKinematicsDomain.DefaultAimWeights.TotalWeight, Is.EqualTo(0.78f).Within(0.0001f));

            // WeaponGripStyle classification
            Assert.That(TacticalRigKinematicsDomain.ResolveWeaponGripStyle("wpn_m9_9mm"), Is.EqualTo(WeaponGripStyle.Pistol));
            Assert.That(TacticalRigKinematicsDomain.ResolveWeaponGripStyle("wpn_m870_pump"), Is.EqualTo(WeaponGripStyle.LongGun));
            Assert.That(TacticalRigKinematicsDomain.ResolveWeaponGripStyle("wpn_arc_disruptor"), Is.EqualTo(WeaponGripStyle.LongGun));
        }
    }
}
