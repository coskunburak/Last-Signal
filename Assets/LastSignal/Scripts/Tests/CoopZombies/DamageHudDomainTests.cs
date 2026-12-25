using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class DamageHudDomainTests
    {
        [Test]
        public void DamageArcPoolState_SeventhHit_RecyclesOldestSlotCleanly()
        {
            var pool = new DamageArcPoolState();
            Float3 pos = Float3.Zero;
            Float3 fwd = new Float3(0f, 0f, 1f);
            Float3 right = new Float3(1f, 0f, 0f);

            for (uint i = 1; i <= 6; i++)
            {
                var evt = new PlayerDamageHitEvent(new Float3(i, 0f, 5f), 20f, 0f, 20f, 0.8f, false, true, i);
                pool.RegisterHit(in evt, pos, fwd, right);
                pool.Step(0.05f, pos, fwd, right);
            }

            Assert.That(pool.ActiveCount, Is.EqualTo(DamageHudDomain.MaxArcSlots));

            // Slot 0 has been stepped 6 times (oldest ElapsedSec = 0.30s)
            float maxElapsed = -1f;
            int expectedOldest = -1;
            for (int i = 0; i < pool.Capacity; i++)
            {
                DamageArcSlot s = pool.GetSlot(i);
                if (s.ElapsedSec > maxElapsed)
                {
                    maxElapsed = s.ElapsedSec;
                    expectedOldest = i;
                }
            }

            var seventh = new PlayerDamageHitEvent(new Float3(0f, 0f, -6f), 25f, 10f, 15f, 0.65f, false, true, 7u);
            int recycledIdx = pool.RegisterHit(in seventh, pos, fwd, right);

            Assert.That(recycledIdx, Is.EqualTo(expectedOldest));
            Assert.That(pool.ActiveCount, Is.EqualTo(DamageHudDomain.MaxArcSlots));
            DamageArcSlot recycledSlot = pool.GetSlot(recycledIdx);
            Assert.That(recycledSlot.SequenceId, Is.EqualTo(7u));
            Assert.That(recycledSlot.ElapsedSec, Is.EqualTo(0f));
            Assert.That(Math.Abs(recycledSlot.CurrentUiRotationZDeg), Is.EqualTo(180f).Within(0.05f));
        }

        [Test]
        public void DamageArcPoolState_LiveRotation_UpdatesBy90DegWhenPlayerTurns()
        {
            var pool = new DamageArcPoolState();
            Float3 pos = Float3.Zero;
            Float3 fwdNorth = new Float3(0f, 0f, 1f);
            Float3 rightEast = new Float3(1f, 0f, 0f);

            // Attacker at +Z (dead ahead -> UI rotation 0 deg)
            var evt = new PlayerDamageHitEvent(new Float3(0f, 0f, 5f), 20f, 0f, 20f, 0.8f, false, true, 1u);
            int idx = pool.RegisterHit(in evt, pos, fwdNorth, rightEast);
            pool.Step(0.04f, pos, fwdNorth, rightEast);
            Assert.That(pool.GetSlot(idx).CurrentUiRotationZDeg, Is.EqualTo(0f).Within(0.05f));

            // Turn player 90 deg right (facing +X, right is -Z): attacker at +Z is now on player's Left -> +90 deg UI rotation (9 o'clock)
            Float3 fwdEast = new Float3(1f, 0f, 0f);
            Float3 rightSouth = new Float3(0f, 0f, -1f);
            pool.Step(0.02f, pos, fwdEast, rightSouth);
            Assert.That(pool.GetSlot(idx).CurrentUiRotationZDeg, Is.EqualTo(90f).Within(0.05f));
        }

        [Test]
        public void DamageHudDomain_ArcAlphaEnvelope_MatchesAttackHoldFadeAndExpiry()
        {
            Assert.That(DamageHudDomain.ComputeArcAlpha(0.00f, 1.15f), Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(DamageHudDomain.ComputeArcAlpha(0.02f, 1.15f), Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(DamageHudDomain.ComputeArcAlpha(0.10f, 1.15f), Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(DamageHudDomain.ComputeArcAlpha(0.24f, 1.15f), Is.EqualTo(1.0f).Within(0.001f));

            // Halfway through fade window [0.24 .. 1.15] => t = 0.5 => (1 - 0.5)^2 = 0.25
            float midFadeTime = 0.24f + (1.15f - 0.24f) * 0.5f;
            Assert.That(DamageHudDomain.ComputeArcAlpha(midFadeTime, 1.15f), Is.EqualTo(0.25f).Within(0.005f));
            Assert.That(DamageHudDomain.ComputeArcAlpha(1.15f, 1.15f), Is.EqualTo(0.0f));
        }

        [Test]
        public void DamagePostProcessState_EnforcesLowHpThresholdDesaturationAndReducedMotionClamps()
        {
            var pp = new DamagePostProcessState();
            pp.Reset();

            // Above 35% HP -> not critical, zero desaturation
            LowHpPostProcessOutput healthy = pp.Step(0.016f, 0.50f, reducedMotion: false);
            Assert.That(healthy.IsCriticalLowHp, Is.False);
            Assert.That(healthy.SaturationOffset, Is.EqualTo(0f));
            Assert.That(healthy.ActiveVolumeWeight, Is.EqualTo(0f));

            // Critical low HP (10%) -> critical, bounded crimson vignette and desaturation
            LowHpPostProcessOutput critical = default;
            for (int i = 0; i < 15; i++)
                critical = pp.Step(0.03f, 0.10f, reducedMotion: false);

            Assert.That(critical.IsCriticalLowHp, Is.True);
            Assert.That(critical.SaturationOffset, Is.LessThan(0f));
            Assert.That(critical.SaturationOffset, Is.GreaterThanOrEqualTo(-28f));
            Assert.That(critical.VignetteIntensity, Is.GreaterThan(0.15f));
            Assert.That(critical.ActiveVolumeWeight, Is.GreaterThan(0.5f));

            // Hit flash Chromatic Aberration respects normal vs reduced motion clamp (<= 0.08)
            pp.Reset();
            pp.TriggerHitFlash();
            LowHpPostProcessOutput normalFlash = pp.Step(0.01f, 0.80f, reducedMotion: false);
            Assert.That(normalFlash.ChromaticAberration, Is.GreaterThan(0.20f));
            Assert.That(normalFlash.ChromaticAberration, Is.LessThanOrEqualTo(DamageHudDomain.NormalHitChromaticAberrationPeak));

            pp.Reset();
            pp.TriggerHitFlash();
            LowHpPostProcessOutput reducedFlash = pp.Step(0.01f, 0.80f, reducedMotion: true);
            Assert.That(reducedFlash.ChromaticAberration, Is.LessThanOrEqualTo(DamageHudDomain.ReducedMotionChromaticAberrationMax + 0.0001f));
        }

        [Test]
        public void DamageHudDomain_ExtremeDtAndNaN_NeverProducesNaNOrInfinity()
        {
            var pool = new DamageArcPoolState();
            var claw = new ScreenClawSlashState();
            var pp = new DamagePostProcessState();

            var evt = new PlayerDamageHitEvent(new Float3(0f, 0f, -5f), 30f, 0f, 30f, 0.25f, false, true, 1u);
            pool.RegisterHit(in evt, Float3.Zero, new Float3(0f, 0f, 1f), new Float3(1f, 0f, 0f));
            claw.TriggerHit(DamageDirectionSector.Rear, 30f);
            pp.TriggerHitFlash();

            float[] badDts = { -1.0f, 0f, 1.0f, 10.0f, float.NaN, float.PositiveInfinity, 0.016f };
            for (int i = 0; i < badDts.Length; i++)
            {
                pool.Step(badDts[i], Float3.Zero, new Float3(0f, 0f, 1f), new Float3(1f, 0f, 0f));
                claw.Step(badDts[i], reducedMotion: false);
                LowHpPostProcessOutput outPp = pp.Step(badDts[i], float.NaN, reducedMotion: false);

                DamageArcSlot slot = pool.GetSlot(0);
                Assert.That(float.IsNaN(slot.CurrentAlpha) || float.IsInfinity(slot.CurrentAlpha), Is.False);
                Assert.That(float.IsNaN(slot.CurrentUiRotationZDeg) || float.IsInfinity(slot.CurrentUiRotationZDeg), Is.False);
                Assert.That(float.IsNaN(claw.GetSectorAlpha(DamageDirectionSector.Rear)), Is.False);
                Assert.That(float.IsNaN(outPp.VignetteIntensity) || float.IsInfinity(outPp.VignetteIntensity), Is.False);
                Assert.That(float.IsNaN(outPp.ChromaticAberration) || float.IsInfinity(outPp.ChromaticAberration), Is.False);
                Assert.That(float.IsNaN(outPp.SaturationOffset) || float.IsInfinity(outPp.SaturationOffset), Is.False);
            }
        }
    }
}
