using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class TacticalLightFeelDomainTests
    {
        [Test]
        public void MuzzleStrobeState_RisesToPeak_DecaysMonotonically_AndTurnsOffAfterDuration()
        {
            var strobe = new MuzzleStrobeState();
            MuzzleStrobeConfig m9 = MuzzleStrobeConfig.ForWeaponId("wpn_m9_9mm");
            MuzzleStrobeConfig m870 = MuzzleStrobeConfig.ForWeaponId("wpn_m870_pump");

            Assert.That(m870.PeakIntensity, Is.GreaterThan(m9.PeakIntensity));
            Assert.That(m870.RangeMeters, Is.GreaterThan(m9.RangeMeters));
            Assert.That(m870.DurationSec, Is.GreaterThan(m9.DurationSec));

            strobe.Trigger(in m9, reducedFlash: false);
            Assert.That(strobe.IsLightActive, Is.True);

            strobe.Step(0.008f);
            float peak = strobe.CurrentIntensity;
            Assert.That(peak, Is.EqualTo(m9.PeakIntensity).Within(0.05f));

            float prev = peak;
            for (int i = 0; i < 6; i++)
            {
                strobe.Step(0.008f);
                if (strobe.IsLightActive)
                {
                    Assert.That(strobe.CurrentIntensity, Is.LessThan(prev));
                    prev = strobe.CurrentIntensity;
                }
            }

            strobe.Step(0.05f);
            Assert.That(strobe.IsLightActive, Is.False);
            Assert.That(strobe.CurrentIntensity, Is.EqualTo(0f));
        }

        [Test]
        public void MuzzleStrobeAndFlicker_ReducedFlash_CapsStrobeTo45Percent_AndSmoothsFlicker()
        {
            var strobe = new MuzzleStrobeState();
            MuzzleStrobeConfig m870 = MuzzleStrobeConfig.M870Pump;
            strobe.Trigger(in m870, reducedFlash: true);
            strobe.Step(0.008f);
            Assert.That(strobe.CurrentIntensity, Is.EqualTo(m870.PeakIntensity * 0.45f).Within(0.05f));

            var flicker = new FlashlightFlickerState();
            flicker.Reset();
            flicker.TriggerHitFlicker(1.0f, reducedFlash: true);
            for (int i = 0; i < 11; i++)
            {
                flicker.Step(0.80f, reducedFlash: true, dt: 0.02f);
                Assert.That(flicker.CurrentIntensityMultiplier, Is.GreaterThanOrEqualTo(0.50f));
            }
            flicker.Step(0.80f, reducedFlash: true, dt: 0.02f);
            Assert.That(flicker.CurrentIntensityMultiplier, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void FlashlightFlickerState_StandardHit_NeverDropsBelow015_AndRecoversCleanly()
        {
            var flicker = new FlashlightFlickerState();
            flicker.Reset();
            flicker.TriggerHitFlicker(1.0f, reducedFlash: false);
            Assert.That(flicker.TriggeredElectricalClickSfx, Is.True);

            float minSeen = 1.0f;
            flicker.Step(0.85f, reducedFlash: false, dt: 0.02f);
            Assert.That(flicker.TriggeredElectricalClickSfx, Is.True);
            minSeen = flicker.CurrentIntensityMultiplier;

            for (int i = 0; i < 10; i++)
            {
                flicker.Step(0.85f, reducedFlash: false, dt: 0.02f);
                Assert.That(flicker.TriggeredElectricalClickSfx, Is.False);
                Assert.That(flicker.CurrentIntensityMultiplier, Is.GreaterThanOrEqualTo(0.15f));
                if (flicker.CurrentIntensityMultiplier < minSeen)
                    minSeen = flicker.CurrentIntensityMultiplier;
            }

            Assert.That(minSeen, Is.LessThan(0.30f));

            flicker.Step(0.85f, reducedFlash: false, dt: 0.02f);
            Assert.That(flicker.CurrentIntensityMultiplier, Is.EqualTo(1.0f).Within(0.001f));
        }

        [Test]
        public void FlashlightFlickerState_CriticalLowHpMicroFlicker_AndBadDtSafety()
        {
            var flicker = new FlashlightFlickerState();
            flicker.Reset();

            // Above 30% HP -> steady 1.0
            for (int i = 0; i < 100; i++)
            {
                flicker.Step(0.50f, reducedFlash: false, dt: 0.05f);
                Assert.That(flicker.CurrentIntensityMultiplier, Is.EqualTo(1.0f));
            }

            // At 10% HP -> periodic micro-flicker dips below 0.90 within ~3s
            float minSeen = 1.0f;
            for (int i = 0; i < 70; i++)
            {
                flicker.Step(0.10f, reducedFlash: false, dt: 0.05f);
                if (flicker.CurrentIntensityMultiplier < minSeen)
                    minSeen = flicker.CurrentIntensityMultiplier;
            }
            Assert.That(minSeen, Is.LessThan(0.90f));
            Assert.That(minSeen, Is.GreaterThanOrEqualTo(0.15f));

            // Bad dt / NaN never produces NaN
            var strobe = new MuzzleStrobeState();
            strobe.Trigger(MuzzleStrobeConfig.M9Tact9mm, false);
            strobe.Step(float.NaN);
            strobe.Step(1.0f);
            Assert.That(float.IsNaN(strobe.CurrentIntensity), Is.False);

            flicker.Step(float.NaN, false, float.NaN);
            flicker.Step(0.10f, false, 1.0f);
            Assert.That(float.IsNaN(flicker.CurrentIntensityMultiplier), Is.False);
        }
    }
}
