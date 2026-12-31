using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class ThirdPersonPostureDomainTests
    {
        [Test]
        public void AimPitch60Degrees_Distributes30_40_30AcrossSpineUpperChestHead()
        {
            var state = new ThirdPersonPostureState();
            state.Reset();

            ThirdPersonPostureSnapshot snap = state.Step(
                Float3.Zero,
                new Float3(0f, 0f, 1f),
                new Float3(1f, 0f, 0f),
                maxSprintSpeed: 7.5f,
                aimPitchDeg: 60f,
                flags: ThirdPersonStanceFlags.None,
                dt: 1f / 60f);

            Assert.That(snap.SpinePitchDeg, Is.EqualTo(18f).Within(0.001f));
            Assert.That(snap.UpperChestPitchDeg, Is.EqualTo(24f).Within(0.001f));
            Assert.That(snap.HeadPitchDeg, Is.EqualTo(18f).Within(0.001f));
            Assert.That(snap.TotalAimPitchDeg, Is.EqualTo(60f).Within(0.001f));
        }

        [Test]
        public void ExtremeAimPitch_ClampsCleanlyToPlusMinus65Degrees()
        {
            var state = new ThirdPersonPostureState();
            state.Reset();

            ThirdPersonPostureSnapshot snapUp = state.Step(
                Float3.Zero,
                new Float3(0f, 0f, 1f),
                new Float3(1f, 0f, 0f),
                maxSprintSpeed: 7.5f,
                aimPitchDeg: 120f,
                flags: ThirdPersonStanceFlags.AimingAds,
                dt: 1f / 60f);

            Assert.That(snapUp.TotalAimPitchDeg, Is.EqualTo(65f).Within(0.001f));
            Assert.That(snapUp.SpinePitchDeg, Is.EqualTo(19.5f).Within(0.001f));
            Assert.That(snapUp.UpperChestPitchDeg, Is.EqualTo(26.0f).Within(0.001f));
            Assert.That(snapUp.HeadPitchDeg, Is.EqualTo(19.5f).Within(0.001f));

            ThirdPersonPostureSnapshot snapDown = state.Step(
                Float3.Zero,
                new Float3(0f, 0f, 1f),
                new Float3(1f, 0f, 0f),
                maxSprintSpeed: 7.5f,
                aimPitchDeg: -120f,
                flags: ThirdPersonStanceFlags.AimingAds,
                dt: 1f / 60f);

            Assert.That(snapDown.TotalAimPitchDeg, Is.EqualTo(-65f).Within(0.001f));
            Assert.That(snapDown.SpinePitchDeg, Is.EqualTo(-19.5f).Within(0.001f));
            Assert.That(snapDown.UpperChestPitchDeg, Is.EqualTo(-26.0f).Within(0.001f));
            Assert.That(snapDown.HeadPitchDeg, Is.EqualTo(-19.5f).Within(0.001f));
        }

        [Test]
        public void ReloadingFlag_SmoothlyLowersLeftHandIkWeightTowardZeroAndRecoversOnFinish()
        {
            var state = new ThirdPersonPostureState();
            state.Reset();
            Assert.That(state.LeftHandIkWeight, Is.EqualTo(1f).Within(0.001f));

            ThirdPersonPostureSnapshot reloadSnap = default;
            for (int i = 0; i < 30; i++)
            {
                reloadSnap = state.Step(
                    Float3.Zero,
                    new Float3(0f, 0f, 1f),
                    new Float3(1f, 0f, 0f),
                    maxSprintSpeed: 7.5f,
                    aimPitchDeg: 0f,
                    flags: ThirdPersonStanceFlags.Reloading,
                    dt: 0.02f);
            }

            Assert.That(reloadSnap.LeftHandIkWeight, Is.LessThan(0.01f));

            ThirdPersonPostureSnapshot recoveredSnap = default;
            for (int i = 0; i < 30; i++)
            {
                recoveredSnap = state.Step(
                    Float3.Zero,
                    new Float3(0f, 0f, 1f),
                    new Float3(1f, 0f, 0f),
                    maxSprintSpeed: 7.5f,
                    aimPitchDeg: 0f,
                    flags: ThirdPersonStanceFlags.None,
                    dt: 0.02f);
            }

            Assert.That(recoveredSnap.LeftHandIkWeight, Is.GreaterThan(0.99f));
        }

        [Test]
        public void DownedFlag_ZeroesAimPitchAndSuppressesLeftHandIk()
        {
            var state = new ThirdPersonPostureState();
            state.Reset();

            ThirdPersonPostureSnapshot snap = default;
            for (int i = 0; i < 25; i++)
            {
                snap = state.Step(
                    Float3.Zero,
                    new Float3(0f, 0f, 1f),
                    new Float3(1f, 0f, 0f),
                    maxSprintSpeed: 7.5f,
                    aimPitchDeg: 45f,
                    flags: ThirdPersonStanceFlags.Downed,
                    dt: 0.02f);
            }

            Assert.That(snap.SpinePitchDeg, Is.EqualTo(0f).Within(0.001f));
            Assert.That(snap.UpperChestPitchDeg, Is.EqualTo(0f).Within(0.001f));
            Assert.That(snap.HeadPitchDeg, Is.EqualTo(0f).Within(0.001f));
            Assert.That(snap.LeftHandIkWeight, Is.LessThan(0.01f));
        }

        [Test]
        public void PlanarLocomotionAndCrouch_SmoothlyConvergeAndClampDeltaTime()
        {
            var state = new ThirdPersonPostureState();
            state.Reset();

            // Even with huge dt = 5.0f, clamping to 0.05s prevents instant snap
            ThirdPersonPostureSnapshot firstStep = state.Step(
                new Float3(7.5f, 0f, 7.5f),
                new Float3(0f, 0f, 1f),
                new Float3(1f, 0f, 0f),
                maxSprintSpeed: 7.5f,
                aimPitchDeg: 10f,
                flags: ThirdPersonStanceFlags.Crouching,
                dt: 5.0f);

            Assert.That(firstStep.SmoothedMoveX, Is.GreaterThan(0.3f).And.LessThan(0.6f));
            Assert.That(firstStep.SmoothedMoveY, Is.GreaterThan(0.3f).And.LessThan(0.6f));
            Assert.That(firstStep.CrouchWeight, Is.GreaterThan(0.3f).And.LessThan(0.6f));

            ThirdPersonPostureSnapshot finalStep = default;
            for (int i = 0; i < 40; i++)
            {
                finalStep = state.Step(
                    new Float3(7.5f, 0f, -3.75f),
                    new Float3(0f, 0f, 1f),
                    new Float3(1f, 0f, 0f),
                    maxSprintSpeed: 7.5f,
                    aimPitchDeg: 10f,
                    flags: ThirdPersonStanceFlags.Crouching,
                    dt: 0.02f);
            }

            Assert.That(finalStep.SmoothedMoveX, Is.EqualTo(1.0f).Within(0.01f));
            Assert.That(finalStep.SmoothedMoveY, Is.EqualTo(-0.5f).Within(0.01f));
            Assert.That(finalStep.CrouchWeight, Is.EqualTo(1.0f).Within(0.01f));
        }

        [Test]
        public void Quantized4BytePackUnpack_RoundTripsWithinToleranceAndZeroNaN()
        {
            Assert.That(QuantizedThirdPersonPosture.WireSizeBytes, Is.EqualTo(4));

            var buffer = new byte[8];
            float[] axisSamples = { -1.0f, -0.73f, -0.25f, 0f, 0.37f, 0.88f, 1.0f };
            float[] pitchSamples = { -65f, -42.4f, -15.2f, 0f, 18.6f, 45.3f, 65f };
            ThirdPersonStanceFlags flagSample = ThirdPersonStanceFlags.Crouching | ThirdPersonStanceFlags.AimingAds | ThirdPersonStanceFlags.Reloading;

            for (int i = 0; i < axisSamples.Length; i++)
            {
                float mx = axisSamples[i];
                float my = axisSamples[axisSamples.Length - 1 - i];
                float pitch = pitchSamples[i];

                QuantizedThirdPersonPosture packed = ThirdPersonPostureCodec.Pack(mx, my, pitch, flagSample);
                int written = ThirdPersonPostureCodec.WriteBytes(in packed, buffer, 2);
                Assert.That(written, Is.EqualTo(4));

                QuantizedThirdPersonPosture readBack = ThirdPersonPostureCodec.ReadBytes(buffer, 2);
                Assert.That(readBack, Is.EqualTo(packed));

                ThirdPersonPostureCodec.Unpack(in readBack, out float outX, out float outY, out float outPitch, out ThirdPersonStanceFlags outFlags);
                Assert.That(float.IsNaN(outX) || float.IsNaN(outY) || float.IsNaN(outPitch), Is.False);
                Assert.That(outX, Is.EqualTo(mx).Within(0.02f));
                Assert.That(outY, Is.EqualTo(my).Within(0.02f));
                Assert.That(outPitch, Is.EqualTo(pitch).Within(1.5f));
                Assert.That(outFlags, Is.EqualTo(flagSample));

                ThirdPersonPostureSnapshot snap = ThirdPersonPostureCodec.UnpackToSnapshot(in readBack);
                Assert.That(snap.TotalAimPitchDeg, Is.EqualTo(outPitch).Within(0.001f));
                Assert.That(snap.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f));
                Assert.That(snap.CrouchWeight, Is.EqualTo(1f).Within(0.001f));
            }
        }

        [Test]
        public void NonFiniteInputs_ProduceFiniteZeroNaNPostureAndQuantizedPayload()
        {
            var state = new ThirdPersonPostureState();
            state.Reset();

            ThirdPersonPostureSnapshot snap = state.Step(
                new Float3(float.NaN, float.PositiveInfinity, float.NegativeInfinity),
                new Float3(float.NaN, 0f, 1f),
                new Float3(1f, 0f, float.NaN),
                maxSprintSpeed: float.NaN,
                aimPitchDeg: float.NaN,
                flags: ThirdPersonStanceFlags.None,
                dt: float.NaN);

            Assert.That(float.IsNaN(snap.SmoothedMoveX) || float.IsInfinity(snap.SmoothedMoveX), Is.False);
            Assert.That(float.IsNaN(snap.SmoothedMoveY) || float.IsInfinity(snap.SmoothedMoveY), Is.False);
            Assert.That(float.IsNaN(snap.CrouchWeight) || float.IsInfinity(snap.CrouchWeight), Is.False);
            Assert.That(float.IsNaN(snap.TotalAimPitchDeg) || float.IsInfinity(snap.TotalAimPitchDeg), Is.False);
            Assert.That(float.IsNaN(snap.LeftHandIkWeight) || float.IsInfinity(snap.LeftHandIkWeight), Is.False);

            QuantizedThirdPersonPosture q = ThirdPersonPostureCodec.Pack(float.NaN, float.PositiveInfinity, float.NegativeInfinity, ThirdPersonStanceFlags.None);
            Assert.That(q.MoveXQuant, Is.EqualTo((sbyte)0));
            Assert.That(q.MoveYQuant, Is.EqualTo((sbyte)0));
            Assert.That(q.AimPitchQuant, Is.EqualTo((sbyte)0));
        }

        [Test]
        public void TacticalThirdPersonOrientation_AlwaysFacesCameraYawOnBackwardAndStrafe_AndLocksDuringFreeLook()
        {
            Assert.That(
                ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(
                    0f,
                    125f,
                    0f,
                    isFreeLooking: false,
                    isCombatLocked: false,
                    isProne: false,
                    out float normalYaw,
                    out float normalTurnSpeed),
                Is.True);
            Assert.That(normalYaw, Is.EqualTo(125f).Within(0.01f));
            Assert.That(normalTurnSpeed, Is.EqualTo(1440f).Within(0.01f));

            Assert.That(
                ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(
                    0f,
                    125f,
                    0f,
                    isFreeLooking: false,
                    isCombatLocked: false,
                    isProne: true,
                    out float proneYaw,
                    out float proneTurnSpeed),
                Is.True);
            Assert.That(proneYaw, Is.EqualTo(125f).Within(0.01f));
            Assert.That(proneTurnSpeed, Is.EqualTo(320f).Within(0.01f));

            Assert.That(
                ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(
                    0f,
                    125f,
                    40f,
                    isFreeLooking: true,
                    isCombatLocked: false,
                    isProne: false,
                    out float freeLookYaw,
                    out float freeLookTurnSpeed),
                Is.False);
            Assert.That(freeLookYaw, Is.EqualTo(40f).Within(0.01f));
            Assert.That(freeLookTurnSpeed, Is.EqualTo(0f).Within(0.01f));

            Assert.That(
                ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(
                    0f,
                    125f,
                    40f,
                    isFreeLooking: true,
                    isCombatLocked: true,
                    isProne: false,
                    out float combatOverrideYaw,
                    out float combatOverrideTurnSpeed),
                Is.True);
            Assert.That(combatOverrideYaw, Is.EqualTo(125f).Within(0.01f));
            Assert.That(combatOverrideTurnSpeed, Is.EqualTo(1440f).Within(0.01f));

            Assert.That(
                ThirdPersonCameraDomain.ResolveSurroundeadBodyOrientation(
                    0f,
                    30f,
                    30f,
                    moveInputX: 0f,
                    moveInputZ: -1f,
                    isCombatLocked: false,
                    isProne: false,
                    out float backwardPressYaw,
                    out _),
                Is.True);
            Assert.That(backwardPressYaw, Is.EqualTo(30f).Within(0.01f),
                "Pressing S must keep 3P character aligned with camera yaw instead of flipping 180 degrees.");
        }
    }
}
