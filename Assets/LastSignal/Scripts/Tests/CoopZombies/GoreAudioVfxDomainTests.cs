using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class GoreAudioVfxDomainTests
    {
        [Test]
        public void ArterialPressure_StartsPositive_PulsesRhythmically_AndReachesZeroAtDuration()
        {
            float pStart = GoreAudioVfxDomain.EvaluateArterialPressure(0f);
            float pPeak1 = GoreAudioVfxDomain.EvaluateArterialPressure(0.104f); // ~1/4 cycle of 2.4Hz
            float pTrough = GoreAudioVfxDomain.EvaluateArterialPressure(0.3125f); // 3/4 cycle of 2.4Hz (sin <= 0)
            float pPeak2 = GoreAudioVfxDomain.EvaluateArterialPressure(0.521f);
            float pEnd = GoreAudioVfxDomain.EvaluateArterialPressure(1.25f);
            float pPast = GoreAudioVfxDomain.EvaluateArterialPressure(2.0f);
            float pNeg = GoreAudioVfxDomain.EvaluateArterialPressure(-0.1f);

            Assert.That(pStart, Is.GreaterThan(0.40f));
            Assert.That(pPeak1, Is.GreaterThan(pTrough));
            Assert.That(pPeak2, Is.GreaterThan(0f));
            Assert.That(pPeak1, Is.GreaterThan(pPeak2));
            Assert.That(pEnd, Is.EqualTo(0f));
            Assert.That(pPast, Is.EqualTo(0f));
            Assert.That(pNeg, Is.EqualTo(0f));
        }

        [Test]
        public void BloodPoolRadius_StartsAt025_IncreasesMonotonically_AndClampsAt135()
        {
            float r0 = GoreAudioVfxDomain.EvaluateBloodPoolRadius(0f);
            Assert.That(r0, Is.EqualTo(0.25f).Within(0.0001f));

            float prev = r0;
            for (int i = 1; i <= 25; i++)
            {
                float t = i * 0.1f;
                float r = GoreAudioVfxDomain.EvaluateBloodPoolRadius(t);
                Assert.That(r, Is.GreaterThanOrEqualTo(prev));
                Assert.That(r, Is.LessThanOrEqualTo(1.35f + 0.0001f));
                prev = r;
            }

            Assert.That(GoreAudioVfxDomain.EvaluateBloodPoolRadius(2.5f), Is.EqualTo(1.35f).Within(0.0001f));
            Assert.That(GoreAudioVfxDomain.EvaluateBloodPoolRadius(5.0f), Is.EqualTo(1.35f).Within(0.0001f));
        }

        [Test]
        public void CrunchSchedule_AndPointBlankLensBlood_MatchSpecAndGuardNaN()
        {
            CrunchAudioSchedule sched = GoreAudioVfxDomain.ComputeCrunchSchedule(isHeadPop: true, caliberEnergy: 80f);
            Assert.That(sched.SubBassDelaySec, Is.EqualTo(0f));
            Assert.That(sched.BoneCrackDelaySec, Is.EqualTo(0f));
            Assert.That(sched.WetBurstDelaySec, Is.EqualTo(0.018f).Within(0.0001f));
            Assert.That(sched.IntensityScale, Is.InRange(0.50f, 1.00f));

            PointBlankLensBloodPlan close = GoreAudioVfxDomain.EvaluatePointBlankLensBlood(1.5f, reducedGore: false);
            Assert.That(close.DropletCount, Is.EqualTo(3));
            Assert.That(close.Intensity, Is.GreaterThan(0.5f));
            Assert.That(close.DurationSec, Is.EqualTo(1.80f).Within(0.0001f));

            PointBlankLensBloodPlan mid = GoreAudioVfxDomain.EvaluatePointBlankLensBlood(2.8f, reducedGore: false);
            Assert.That(mid.DropletCount, Is.EqualTo(2));
            Assert.That(mid.Intensity, Is.GreaterThanOrEqualTo(0.25f));

            PointBlankLensBloodPlan far = GoreAudioVfxDomain.EvaluatePointBlankLensBlood(3.6f, reducedGore: false);
            Assert.That(far.DropletCount, Is.EqualTo(0));
            Assert.That(far.Intensity, Is.EqualTo(0f));

            PointBlankLensBloodPlan reduced = GoreAudioVfxDomain.EvaluatePointBlankLensBlood(1.0f, reducedGore: true);
            Assert.That(reduced.DropletCount, Is.EqualTo(0));
            Assert.That(reduced.Intensity, Is.EqualTo(0f));

            Assert.That(float.IsNaN(GoreAudioVfxDomain.EvaluateArterialPressure(float.NaN)), Is.False);
            Assert.That(float.IsNaN(GoreAudioVfxDomain.EvaluateBloodPoolRadius(float.PositiveInfinity)), Is.False);
            Assert.That(GoreAudioVfxDomain.ClampDt(float.NaN), Is.EqualTo(0f));
            Assert.That(GoreAudioVfxDomain.ClampDt(1.0f), Is.EqualTo(0.05f));
        }

        [Test]
        public void BallisticGibVelocity_StaysWithin30DegCone_AndSpinIn400To900Range()
        {
            Float3 fwd = new Float3(0f, 0f, 1f);
            int count = GoreAudioVfxDomain.ResolveGibCount(isHeadPop: true, seed: 7u);
            Assert.That(count, Is.InRange(8, 10));

            for (int i = 0; i < count; i++)
            {
                GoreAudioVfxDomain.ComputeBallisticGibVelocity(
                    fwd,
                    6.8f,
                    i,
                    seed: 0xABCDEFu,
                    out Float3 linVel,
                    out Float3 angVel,
                    out float scale);

                Assert.That(linVel.IsFinite, Is.True);
                Assert.That(angVel.IsFinite, Is.True);
                Assert.That(scale, Is.InRange(0.75f, 1.30f));

                float dot = (linVel.Z) / linVel.Magnitude;
                Assert.That(dot, Is.GreaterThanOrEqualTo(GoreAudioVfxDomain.CosGibExitConeHalfAngle - 0.001f));
                Assert.That(angVel.Magnitude, Is.InRange(399.0f, 901.0f));
            }
        }

        [Test]
        public void PhysicsBloodStreamDomain_AccumulatesByAreaConservation_StepsBallisticsWithGravity_AndGuardsNaN()
        {
            float r1 = PhysicsBloodStreamDomain.ComputeAccumulatedPoolRadius(0f, 0.055f);
            float r2 = PhysicsBloodStreamDomain.ComputeAccumulatedPoolRadius(r1, 0.085f);
            float r3 = PhysicsBloodStreamDomain.ComputeAccumulatedPoolRadius(r2, 0.120f);
            Assert.That(r1, Is.GreaterThanOrEqualTo(PhysicsBloodStreamDomain.MinLandingSplashRadiusM));
            Assert.That(r2, Is.GreaterThan(r1));
            Assert.That(r3, Is.GreaterThan(r2));

            float rMax = PhysicsBloodStreamDomain.ComputeAccumulatedPoolRadius(1.30f, 25f);
            Assert.That(rMax, Is.EqualTo(PhysicsBloodStreamDomain.MaxAccumulatedPoolRadiusM).Within(0.0001f));

            float rNan = PhysicsBloodStreamDomain.ComputeAccumulatedPoolRadius(float.NaN, float.PositiveInfinity);
            Assert.That(float.IsNaN(rNan) || float.IsInfinity(rNan), Is.False);
            Assert.That(rNan, Is.EqualTo(PhysicsBloodStreamDomain.MinLandingSplashRadiusM).Within(0.0001f));

            var pos = new Float3(0f, 1.5f, 0f);
            var vel = new Float3(0f, 1.0f, 4.0f);
            for (int i = 0; i < 15; i++)
                PhysicsBloodStreamDomain.StepBallisticPacket(ref pos, ref vel, 0.04f);

            Assert.That(pos.IsFinite && vel.IsFinite, Is.True);
            Assert.That(vel.Y, Is.LessThan(0f), "Gravity must pull ballistic blood packets downward.");
            Assert.That(pos.Z, Is.GreaterThan(1.0f));

            PhysicsBloodStreamDomain.ComputeArterialSpurtPacketVelocity(
                new Float3(0f, 1f, 0.25f),
                0.85f,
                0,
                12345u,
                out Float3 arterialVel,
                out float arterialArea);
            Assert.That(arterialVel.IsFinite, Is.True);
            Assert.That(arterialVel.Magnitude, Is.GreaterThan(2.0f));
            Assert.That(arterialArea, Is.GreaterThan(0.04f));

            PhysicsBloodStreamDomain.ComputeKillImpactSprayVelocity(
                new Float3(0f, 0f, 1f),
                isCriticalOrSever: true,
                0,
                54321u,
                out Float3 killVel,
                out float killArea);
            Assert.That(killVel.IsFinite, Is.True);
            Assert.That(killVel.Magnitude, Is.GreaterThan(3.5f));
            Assert.That(killArea, Is.GreaterThan(0.05f));
        }
    }
}
