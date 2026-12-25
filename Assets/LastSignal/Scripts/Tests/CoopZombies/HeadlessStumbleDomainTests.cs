using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class HeadlessStumbleDomainTests
    {
        [Test]
        public void HeadlessStumble_ForwardSpeedDecaysMonotonicallyToZero_AndEmitsCollapseAtDuration()
        {
            var stumble = default(HeadlessStumbleState);
            stumble.BeginStumble(1.30f);

            Assert.That(stumble.IsActive, Is.True);
            Assert.That(stumble.DurationSec, Is.EqualTo(1.30f).Within(0.0001f));

            float previousForwardSpeed = float.MaxValue;
            bool collapsed = false;
            int stepCount = 0;

            while (!collapsed && stepCount < 100)
            {
                stepCount++;
                HeadlessStumbleStepResult res = stumble.Step(baseWalkSpeedMps: 2.5f, dt: 0.05f);
                if (res.TriggerRagdollCollapse)
                {
                    collapsed = true;
                    Assert.That(res.IsStumbling, Is.False);
                    Assert.That(res.ForwardSpeedMps, Is.EqualTo(0f));
                    Assert.That(res.LateralSwayMps, Is.EqualTo(0f));
                    Assert.That(stumble.IsActive, Is.False);
                }
                else
                {
                    Assert.That(res.IsStumbling, Is.True);
                    Assert.That(res.ForwardSpeedMps, Is.LessThan(previousForwardSpeed));
                    Assert.That(res.ForwardSpeedMps, Is.GreaterThanOrEqualTo(0f));
                    Assert.That(MathF.Abs(res.LateralSwayMps), Is.LessThanOrEqualTo(0.4501f));
                    previousForwardSpeed = res.ForwardSpeedMps;
                }
            }

            Assert.That(collapsed, Is.True, "Headless stumble must emit TriggerRagdollCollapse at DurationSec.");
            Assert.That(stepCount, Is.EqualTo(26)); // 26 * 0.05s = 1.30s
        }

        [Test]
        public void RagdollImpulseCalculator_ScalesDownWithDistance_AndGuardsNaNInfinity()
        {
            RagdollImpulseCalculator.GetWeaponImpulseProfile(
                "wpn_m870_pump",
                out float m870Base,
                out float m870Start,
                out float m870End);

            Float3 close = RagdollImpulseCalculator.ComputeClampedImpulse(
                new Float3(0f, 0f, 1f), m870Base, distanceMeters: 4.0f, m870Start, m870End);
            Float3 mid = RagdollImpulseCalculator.ComputeClampedImpulse(
                new Float3(0f, 0f, 1f), m870Base, distanceMeters: 8.5f, m870Start, m870End);
            Float3 far = RagdollImpulseCalculator.ComputeClampedImpulse(
                new Float3(0f, 0f, 1f), m870Base, distanceMeters: 15.0f, m870Start, m870End);

            Assert.That(close.Magnitude, Is.EqualTo(38.0f).Within(0.01f));
            Assert.That(mid.Magnitude, Is.EqualTo(28.0f).Within(0.01f));
            Assert.That(far.Magnitude, Is.EqualTo(18.0f).Within(0.01f));

            Float3 clampedVel = RagdollImpulseCalculator.ClampBoneVelocity(new Float3(30f, 10f, 0f));
            Assert.That(clampedVel.Magnitude, Is.EqualTo(9.5f).Within(0.001f));

            Float3 guarded = RagdollImpulseCalculator.ComputeClampedImpulse(
                new Float3(float.NaN, float.PositiveInfinity, 0f),
                float.NaN,
                float.NegativeInfinity,
                -1f,
                float.NaN);
            Assert.That(guarded.IsFinite, Is.True);
            Assert.That(guarded.Magnitude, Is.EqualTo(0f));

            var stumble = default(HeadlessStumbleState);
            stumble.BeginStumble(float.NaN);
            HeadlessStumbleStepResult nanStep = stumble.Step(float.PositiveInfinity, float.NaN);
            Assert.That(float.IsNaN(nanStep.ForwardSpeedMps), Is.False);
            Assert.That(float.IsNaN(nanStep.LateralSwayMps), Is.False);
        }

        [Test]
        public void DeterministicStumbleChance_OnlyTriggersForStandardAndStalkerNonPointBlank()
        {
            Assert.That(
                HeadlessStumbleState.ShouldTriggerHeadlessStumble(
                    OrganicDismembermentCalculator.ArchetypeBrute, isPointBlank: false, 123u, out _),
                Is.False);

            Assert.That(
                HeadlessStumbleState.ShouldTriggerHeadlessStumble(
                    OrganicDismembermentCalculator.ArchetypeStandard, isPointBlank: true, 123u, out _),
                Is.False);

            int triggeredCount = 0;
            for (uint seed = 1; seed <= 200; seed++)
            {
                if (HeadlessStumbleState.ShouldTriggerHeadlessStumble(
                        OrganicDismembermentCalculator.ArchetypeStandard,
                        isPointBlank: false,
                        seed,
                        out float dur))
                {
                    triggeredCount++;
                    Assert.That(dur, Is.InRange(1.10f, 1.55f));
                }
            }

            Assert.That(triggeredCount, Is.InRange(65, 115),
                "Deterministic 45% stumble chance across 200 seeds should trigger around ~90 times.");
        }

        [Test]
        public void DismembermentNetSnapshot_PacksInto5Bytes_AndRoundTripsMaskAndDirection()
        {
            Assert.That(DismembermentNetSnapshot.WireSizeBytes, Is.EqualTo(5));

            DismembermentMask mask = DismembermentMask.HeadMangled
                                   | DismembermentMask.LeftUpperArm
                                   | DismembermentMask.LeftForearm
                                   | DismembermentMask.RightLeg;

            Float3 dir = new Float3(-0.6f, 0.2f, 0.7745967f);
            DismembermentNetSnapshot snap = DismembermentNetSnapshot.Pack(mask, dir);

            Assert.That((DismembermentMask)snap.Mask, Is.EqualTo(mask));
            Float3 unpacked = snap.UnpackDirection();
            Assert.That(unpacked.IsFinite, Is.True);
            Assert.That(unpacked.Magnitude, Is.EqualTo(1.0f).Within(0.02f));
            Assert.That(unpacked.X, Is.EqualTo(dir.X).Within(0.02f));
            Assert.That(unpacked.Y, Is.EqualTo(dir.Y).Within(0.02f));
            Assert.That(unpacked.Z, Is.EqualTo(dir.Z).Within(0.02f));
        }
    }
}
