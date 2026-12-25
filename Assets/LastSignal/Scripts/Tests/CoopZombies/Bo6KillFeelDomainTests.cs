using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class Bo6KillFeelDomainTests
    {
        [Test]
        public void ComboState_RapidKillsWithinWindow_EscalatePitchUpTo132_AndResetAfter220Seconds()
        {
            var combo = new KillComboState();
            float prevPitch = 0f;

            for (int i = 0; i < 8; i++)
            {
                Bo6KillConfirmOutput outSample = combo.RegisterKill(KillFeedbackType.CriticalHeadKill, reducedCameraShake: false);
                Assert.That(outSample.ReliefChimePitch, Is.GreaterThanOrEqualTo(prevPitch));
                Assert.That(outSample.ReliefChimePitch, Is.InRange(KillComboState.MinReliefChimePitch, KillComboState.MaxReliefChimePitch));
                Assert.That(outSample.HitmarkerScalePunch, Is.EqualTo(1.55f).Within(0.0001f));
                Assert.That(outSample.HitmarkerTwistDeg, Is.EqualTo(12.0f).Within(0.0001f));
                Assert.That(outSample.FovPulseDeg, Is.EqualTo(-0.85f).Within(0.0001f));
                Assert.That(outSample.MicroHitstopSec, Is.EqualTo(0.022f).Within(0.0001f));
                Assert.That(outSample.GibCount, Is.EqualTo(10));
                prevPitch = outSample.ReliefChimePitch;
                combo.Step(0.04f);
            }

            Assert.That(combo.ComboCount, Is.EqualTo(KillComboState.MaxComboCount));
            Assert.That(prevPitch, Is.LessThanOrEqualTo(1.32f + 0.0001f));
            Assert.That(prevPitch, Is.GreaterThan(1.25f));

            // Advance past 2.20s window using clamped steps
            for (int i = 0; i < 50; i++)
                combo.Step(0.05f); // 2.50s total

            Assert.That(combo.ComboCount, Is.EqualTo(0));
            Assert.That(combo.WindowRemainingSec, Is.EqualTo(0f));

            Bo6KillConfirmOutput resetKill = combo.RegisterKill(KillFeedbackType.CriticalHeadKill, reducedCameraShake: true);
            Assert.That(resetKill.ReliefChimePitch, Is.EqualTo(KillComboState.CriticalBasePitch).Within(0.0001f));
            Assert.That(resetKill.FovPulseDeg, Is.EqualTo(-0.85f * 0.25f).Within(0.0001f));
        }

        [Test]
        public void ThreeTierGibBurst_MatchesExact30_50_20Distribution_BoundedSpeeds_AndZeroNaN()
        {
            var headPopBuffer = new Bo6GibBurstSample[10];
            float m870Speed = Bo6KillFeelDomain.GetCaliberBaseSpeedMps("wpn_m870_pump");
            Assert.That(m870Speed, Is.EqualTo(8.8f).Within(0.0001f));

            int count = Bo6KillFeelDomain.ComputeGibBurst(
                new Float3(0f, 0f, 1f),
                m870Speed,
                Bo6KillFeelDomain.HeadPopGibCount,
                seed: 0x12345678u,
                headPopBuffer);

            Assert.That(count, Is.EqualTo(10));

            int tier0 = 0;
            int tier1 = 0;
            int tier2 = 0;
            for (int i = 0; i < count; i++)
            {
                Bo6GibBurstSample s = headPopBuffer[i];
                Assert.That(s.LinearVelocity.IsFinite, Is.True);
                Assert.That(s.AngularVelocityDeg.IsFinite, Is.True);
                Assert.That(float.IsNaN(s.ScaleMultiplier) || float.IsInfinity(s.ScaleMultiplier), Is.False);

                float speedRatio = s.LinearVelocity.Magnitude / m870Speed;
                float spinMag = s.AngularVelocityDeg.Magnitude;

                switch (s.Tier)
                {
                    case GibBallisticTier.FastBoneSplinter:
                        tier0++;
                        Assert.That(speedRatio, Is.InRange(1.349f, 1.751f));
                        Assert.That(spinMag, Is.InRange(719f, 1201f));
                        break;
                    case GibBallisticTier.MediumWetChunk:
                        tier1++;
                        Assert.That(speedRatio, Is.InRange(0.749f, 1.251f));
                        Assert.That(spinMag, Is.InRange(419f, 841f));
                        break;
                    case GibBallisticTier.HeavyLobbedGore:
                        tier2++;
                        Assert.That(speedRatio, Is.InRange(0.349f, 0.651f));
                        Assert.That(spinMag, Is.InRange(179f, 421f));
                        break;
                }
            }

            Assert.That(tier0, Is.EqualTo(3));
            Assert.That(tier1, Is.EqualTo(5));
            Assert.That(tier2, Is.EqualTo(2));

            // 100-sample distribution check
            var largeBuffer = new Bo6GibBurstSample[100];
            Bo6KillFeelDomain.ComputeGibBurst(new Float3(float.NaN, 0f, float.PositiveInfinity), float.NaN, 100, 99u, largeBuffer);
            int l0 = 0, l1 = 0, l2 = 0;
            for (int i = 0; i < 100; i++)
            {
                Assert.That(largeBuffer[i].LinearVelocity.IsFinite, Is.True);
                Assert.That(largeBuffer[i].AngularVelocityDeg.IsFinite, Is.True);
                if (largeBuffer[i].Tier == GibBallisticTier.FastBoneSplinter) l0++;
                else if (largeBuffer[i].Tier == GibBallisticTier.MediumWetChunk) l1++;
                else l2++;
            }
            Assert.That(l0, Is.EqualTo(30));
            Assert.That(l1, Is.EqualTo(50));
            Assert.That(l2, Is.EqualTo(20));
        }

        [Test]
        public void AsymmetricRagdollTorque_LeftVsRightShoulderProduceOppositeYawSpin_AndVelocityClampsAt95()
        {
            Bo6RagdollTorqueImpulse leftImp = Bo6KillFeelDomain.ComputeRagdollTorqueImpulse(
                LimbZone.LeftUpperArm,
                new Float3(0f, 0f, 1f),
                24.0f,
                seed: 77u);
            Bo6RagdollTorqueImpulse rightImp = Bo6KillFeelDomain.ComputeRagdollTorqueImpulse(
                LimbZone.RightUpperArm,
                new Float3(0f, 0f, 1f),
                24.0f,
                seed: 77u);
            Bo6RagdollTorqueImpulse headImp = Bo6KillFeelDomain.ComputeRagdollTorqueImpulse(
                LimbZone.Head,
                new Float3(0f, 0f, 1f),
                24.0f,
                seed: 77u);
            Bo6RagdollTorqueImpulse legImp = Bo6KillFeelDomain.ComputeRagdollTorqueImpulse(
                LimbZone.LeftLeg,
                new Float3(0f, 0f, 1f),
                24.0f,
                seed: 77u);

            Assert.That(leftImp.SpinTorqueNms.Y, Is.GreaterThan(0f));
            Assert.That(rightImp.SpinTorqueNms.Y, Is.LessThan(0f));
            Assert.That(headImp.SpinTorqueNms.X, Is.LessThan(0f));
            Assert.That(legImp.SpinTorqueNms.X, Is.GreaterThan(0f));

            Float3 clamped = Bo6KillFeelDomain.ClampRagdollVelocity(new Float3(30f, 40f, 50f));
            Assert.That(clamped.IsFinite, Is.True);
            Assert.That(clamped.Magnitude, Is.LessThanOrEqualTo(Bo6KillFeelDomain.MaxRagdollBoneSpeedMps + 0.0001f));

            Float3 nanClamped = Bo6KillFeelDomain.ClampRagdollVelocity(new Float3(float.NaN, float.NegativeInfinity, 2f));
            Assert.That(nanClamped.IsFinite, Is.True);
        }

        [Test]
        public void FovPulseCurve_AndSixByteNetPayload_MatchContract()
        {
            Assert.That(Bo6KillFeelDomain.EvaluateFovPulseDeltaDeg(0f, -0.85f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(Bo6KillFeelDomain.EvaluateFovPulseDeltaDeg(0.025f, -0.85f), Is.EqualTo(-0.85f).Within(0.0001f));
            Assert.That(Bo6KillFeelDomain.EvaluateFovPulseDeltaDeg(0.06f, -0.85f), Is.LessThan(0f));
            Assert.That(Bo6KillFeelDomain.EvaluateFovPulseDeltaDeg(0.11f, -0.85f), Is.EqualTo(0f));
            Assert.That(Bo6KillFeelDomain.EvaluateFovPulseDeltaDeg(float.NaN, -0.85f), Is.EqualTo(0f));

            Assert.That(Bo6ExplosiveGoreNetPayload.WireSizeBytes, Is.EqualTo(6));
            Bo6ExplosiveGoreNetPayload packed = Bo6ExplosiveGoreNetPayload.Pack(
                KillFeedbackType.CriticalHeadKill,
                LimbZone.Head,
                8.8f,
                new Float3(0.3f, 0.1f, 0.95f));

            Assert.That(packed.FeedbackType, Is.EqualTo((byte)KillFeedbackType.CriticalHeadKill));
            Assert.That(packed.UnpackCaliberSpeedMps(), Is.EqualTo(8.8f).Within(0.05f));
            Float3 unpacked = packed.UnpackDirection();
            Assert.That(unpacked.Magnitude, Is.EqualTo(1.0f).Within(0.01f));
            Assert.That(unpacked.Z, Is.GreaterThan(0.90f));
        }
    }
}
