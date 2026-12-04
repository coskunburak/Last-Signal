using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class S010_Four_Tier_Hitmarkers_and_Feedback_VerificationTests
    {
        [Test]
        public void BalanceCatalog_FeedbackConstants_AreExactAndChecksumProtectedLocaleInvariantly()
        {
            Assert.That(BalanceCatalog.ArmoredRiotTorsoMitigation, Is.EqualTo(0.40f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskNoduleMultiplier, Is.EqualTo(3.00f).Within(0.0001f));
            Assert.That(BalanceCatalog.HitmarkerBodySeconds, Is.EqualTo(0.10f).Within(0.0001f));
            Assert.That(BalanceCatalog.HitmarkerArmorSeconds, Is.EqualTo(0.12f).Within(0.0001f));
            Assert.That(BalanceCatalog.HitmarkerCritSeconds, Is.EqualTo(0.14f).Within(0.0001f));
            Assert.That(BalanceCatalog.HitmarkerKillSeconds, Is.EqualTo(0.18f).Within(0.0001f));

            CultureInfo orig = CultureInfo.CurrentCulture;
            CultureInfo origUi = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
                CatalogChecksum tr = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                CultureInfo.CurrentUICulture = new CultureInfo("en-US");
                CatalogChecksum en = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                Assert.That(tr, Is.EqualTo(en));
                Assert.That(tr.Hex.Length, Is.EqualTo(64));
            }
            finally
            {
                CultureInfo.CurrentCulture = orig;
                CultureInfo.CurrentUICulture = origUi;
            }
        }

        [Test]
        public void HitFeedbackTierResolver_ClassifiesAllZonesArmorAndKillPrecedence()
        {
            Assert.That(HitFeedbackTierResolver.Resolve(false, false, HitZoneKind.Torso, false), Is.EqualTo(HitFeedbackTier.None));
            Assert.That(HitFeedbackTierResolver.Resolve(false, true, HitZoneKind.Head, false), Is.EqualTo(HitFeedbackTier.None));

            Assert.That(HitFeedbackTierResolver.Resolve(true, true, HitZoneKind.Torso, true), Is.EqualTo(HitFeedbackTier.KillOrDismember));
            Assert.That(HitFeedbackTierResolver.Resolve(true, true, HitZoneKind.Head, false), Is.EqualTo(HitFeedbackTier.KillOrDismember));

            Assert.That(HitFeedbackTierResolver.Resolve(true, false, HitZoneKind.Head, false), Is.EqualTo(HitFeedbackTier.CriticalHead));
            Assert.That(HitFeedbackTierResolver.Resolve(true, false, HitZoneKind.BossNodule, false), Is.EqualTo(HitFeedbackTier.CriticalHead));

            Assert.That(HitFeedbackTierResolver.Resolve(true, false, HitZoneKind.ArmorVest, false), Is.EqualTo(HitFeedbackTier.ArmorDeflect));
            Assert.That(HitFeedbackTierResolver.Resolve(true, false, HitZoneKind.Torso, true), Is.EqualTo(HitFeedbackTier.ArmorDeflect));

            Assert.That(HitFeedbackTierResolver.Resolve(true, false, HitZoneKind.Torso, false), Is.EqualTo(HitFeedbackTier.Body));
            Assert.That(HitFeedbackTierResolver.Resolve(true, false, HitZoneKind.LeftArm, false), Is.EqualTo(HitFeedbackTier.Body));
            Assert.That(HitFeedbackTierResolver.Resolve(true, false, HitZoneKind.RightLeg, false), Is.EqualTo(HitFeedbackTier.Body));
        }

        [Test]
        public void HitFeedbackTierResolver_DurationsAndShapes_MatchFourTierSpec()
        {
            Assert.That(HitFeedbackTierResolver.GetDurationSeconds(HitFeedbackTier.None), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(HitFeedbackTierResolver.GetDurationSeconds(HitFeedbackTier.Body), Is.EqualTo(0.10f).Within(0.0001f));
            Assert.That(HitFeedbackTierResolver.GetDurationSeconds(HitFeedbackTier.ArmorDeflect), Is.EqualTo(0.12f).Within(0.0001f));
            Assert.That(HitFeedbackTierResolver.GetDurationSeconds(HitFeedbackTier.CriticalHead), Is.EqualTo(0.14f).Within(0.0001f));
            Assert.That(HitFeedbackTierResolver.GetDurationSeconds(HitFeedbackTier.KillOrDismember), Is.EqualTo(0.18f).Within(0.0001f));

            Assert.That(HitFeedbackTierResolver.GetShape(HitFeedbackTier.None), Is.EqualTo(HitmarkerShapeKind.None));
            Assert.That(HitFeedbackTierResolver.GetShape(HitFeedbackTier.Body), Is.EqualTo(HitmarkerShapeKind.Plus));
            Assert.That(HitFeedbackTierResolver.GetShape(HitFeedbackTier.ArmorDeflect), Is.EqualTo(HitmarkerShapeKind.Chevron));
            Assert.That(HitFeedbackTierResolver.GetShape(HitFeedbackTier.CriticalHead), Is.EqualTo(HitmarkerShapeKind.CrossX));
            Assert.That(HitFeedbackTierResolver.GetShape(HitFeedbackTier.KillOrDismember), Is.EqualTo(HitmarkerShapeKind.BoldCrossX));
        }

        [Test]
        public void HitFeedbackTierResolver_ColorblindPalettes_HaveStrongPerceptualSeparationForAllModes()
        {
            ColorblindPaletteMode[] modes =
            {
                ColorblindPaletteMode.Default,
                ColorblindPaletteMode.Protanopia,
                ColorblindPaletteMode.Deuteranopia,
                ColorblindPaletteMode.Tritanopia
            };

            HitFeedbackTier[] tiers =
            {
                HitFeedbackTier.Body,
                HitFeedbackTier.ArmorDeflect,
                HitFeedbackTier.CriticalHead,
                HitFeedbackTier.KillOrDismember
            };

            for (int m = 0; m < modes.Length; m++)
            {
                ColorblindPaletteMode mode = modes[m];
                RgbaColor noneColor = HitFeedbackTierResolver.GetTierColor(HitFeedbackTier.None, mode);
                Assert.That(noneColor.A, Is.EqualTo(0f));

                for (int i = 0; i < tiers.Length; i++)
                {
                    RgbaColor ci = HitFeedbackTierResolver.GetTierColor(tiers[i], mode);
                    Assert.That(ci.A, Is.GreaterThanOrEqualTo(0.90f));

                    for (int j = i + 1; j < tiers.Length; j++)
                    {
                        RgbaColor cj = HitFeedbackTierResolver.GetTierColor(tiers[j], mode);
                        float distSq = RgbaColor.ColorDistanceSq(ci, cj);
                        Assert.That(
                            distSq,
                            Is.GreaterThanOrEqualTo(0.08f),
                            $"Mode {mode}: tiers {tiers[i]} and {tiers[j]} too close (distSq={distSq:F4}).");
                    }
                }
            }

            var c1 = HitFeedbackTierResolver.GetTierColor(HitFeedbackTier.CriticalHead, ColorblindPaletteMode.Default);
            var c2 = HitFeedbackTierResolver.GetTierColor(HitFeedbackTier.CriticalHead, ColorblindPaletteMode.Default);
            var c3 = HitFeedbackTierResolver.GetTierColor(HitFeedbackTier.Body, ColorblindPaletteMode.Default);
            var armorDefault = HitFeedbackTierResolver.GetTierColor(HitFeedbackTier.ArmorDeflect, ColorblindPaletteMode.Default);
            Assert.That(armorDefault, Is.EqualTo(new RgbaColor(0.72f, 0.76f, 0.80f, 0.95f)));
            Assert.That(c1 == c2, Is.True);
            Assert.That(c1 != c3, Is.True);
            Assert.That(c1.GetHashCode(), Is.EqualTo(c2.GetHashCode()));
        }

        [Test]
        public void CrosshairBloomDomain_ExpandsOnShotMoveSprintAir_ContractsOnAdsAndDeadEye_AndZeroAlloc()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec carbine = catalog.GetBallistics(new WeaponId("wpn_ar556_carbine"));
            var bloom = new CrosshairBloomDomain();

            // Stationary hipfire baseline
            bloom.Tick(0f, carbine, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 0f, isSprinting: false, isGrounded: true, hasActiveHitmarker: false);
            float baseHipSpread = bloom.CurrentSpreadDegrees;
            float baseHipGap = bloom.GapPixels;
            Assert.That(bloom.CrosshairAlpha, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(baseHipGap, Is.InRange(CrosshairBloomDomain.MinGapPixels, CrosshairBloomDomain.MaxGapPixels));

            // Shot kick expands spread and gap
            bloom.NotifyShot(carbine.RecoilPitchDegrees, baseHipSpread, isAiming: false);
            Assert.That(bloom.DynamicKickDegrees, Is.GreaterThan(0f));
            Assert.That(bloom.CurrentSpreadDegrees, Is.GreaterThan(baseHipSpread));
            Assert.That(bloom.GapPixels, Is.GreaterThan(baseHipGap));

            // Recovery over time brings kick back to zero
            for (int i = 0; i < 60; i++)
                bloom.Tick(1f / 60f, carbine, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 0f, isSprinting: false, isGrounded: true, hasActiveHitmarker: false);
            Assert.That(bloom.DynamicKickDegrees, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(bloom.CurrentSpreadDegrees, Is.EqualTo(baseHipSpread).Within(0.01f));

            // Sprint + airborne expands spread
            bloom.Tick(0f, carbine, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 6.5f, isSprinting: true, isGrounded: false, hasActiveHitmarker: false);
            float sprintAirSpread = bloom.CurrentSpreadDegrees;
            Assert.That(sprintAirSpread, Is.GreaterThan(baseHipSpread));

            // Full ADS contracts spread and fades crosshair alpha, unless active hitmarker boosts reticle visibility
            bloom.Tick(0f, carbine, isAiming: true, hasDeadEye: false, adsAmount01: 1f, horizontalSpeedMps: 0f, isSprinting: false, isGrounded: true, hasActiveHitmarker: false);
            float adsSpread = bloom.CurrentSpreadDegrees;
            float adsAlphaNoHit = bloom.CrosshairAlpha;
            Assert.That(adsSpread, Is.LessThan(baseHipSpread));
            Assert.That(adsAlphaNoHit, Is.LessThan(0.5f));

            bloom.Tick(0f, carbine, isAiming: true, hasDeadEye: true, adsAmount01: 1f, horizontalSpeedMps: 0f, isSprinting: false, isGrounded: true, hasActiveHitmarker: true);
            Assert.That(bloom.CurrentSpreadDegrees, Is.LessThan(adsSpread));
            Assert.That(bloom.CrosshairAlpha, Is.GreaterThanOrEqualTo(0.75f));

            bloom.Reset();
            Assert.That(bloom.CurrentSpreadDegrees, Is.EqualTo(0f));
            Assert.That(bloom.GapPixels, Is.EqualTo(CrosshairBloomDomain.MinGapPixels));

            // Zero-GC steady-state verification
            RunCrosshairBloomHotLoop(bloom, carbine, 5);
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            RunCrosshairBloomHotLoop(bloom, carbine, 600);
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L), $"Expected 0 allocated bytes, got {afterBytes - beforeBytes}.");
        }

        private static void RunCrosshairBloomHotLoop(CrosshairBloomDomain bloom, WeaponBallisticsSpec carbine, int iterations)
        {
            for (int i = 0; i < iterations; i++)
            {
                if (i % 20 == 0)
                    bloom.NotifyShot(carbine.RecoilPitchDegrees, carbine.HipfireSpreadDegrees, isAiming: false);
                bloom.Tick(1f / 60f, carbine, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 3.2f, isSprinting: false, isGrounded: true, hasActiveHitmarker: true);
            }
        }

        [Test]
        public void FloatingSpToastBuffer_EnforcesFifoRingEviction_ExpiresByAge_AndZeroAlloc()
        {
            var buffer = new FloatingSpToastBuffer();
            Assert.That(buffer.Capacity, Is.EqualTo(FloatingSpToastBuffer.DefaultCapacity));
            Assert.That(buffer.Capacity, Is.EqualTo(16));

            // Push 20 items into capacity 16 -> 4 oldest evicted strictly FIFO (SP 1..4 evicted, 5..20 retained)
            for (int i = 1; i <= 20; i++)
                buffer.Push(i * 10, i % 2 == 0 ? HitFeedbackTier.KillOrDismember : HitFeedbackTier.Body);

            Assert.That(buffer.ActiveCount, Is.EqualTo(16));
            Assert.That(buffer.TotalPushed, Is.EqualTo(20));
            Assert.That(buffer.EvictionCount, Is.EqualTo(4));

            bool saw50 = false;
            bool saw40 = false;
            for (int i = 0; i < buffer.Capacity; i++)
            {
                FloatingSpToastEntry entry = buffer.GetEntry(i);
                Assert.That(entry.Active, Is.True);
                if (entry.SpDelta == 50) saw50 = true;
                if (entry.SpDelta == 40) saw40 = true;
            }
            Assert.That(saw50, Is.True);
            Assert.That(saw40, Is.False);

            // Tick past default 0.95s lifetime -> all expire
            buffer.Tick(1.00f);
            Assert.That(buffer.ActiveCount, Is.EqualTo(0));

            buffer.Push(130, HitFeedbackTier.KillOrDismember, durationSeconds: 0.95f);
            Assert.That(buffer.ActiveCount, Is.EqualTo(1));
            buffer.Clear();
            Assert.That(buffer.ActiveCount, Is.EqualTo(0));
            Assert.That(buffer.GetEntry(0).Active, Is.False);

            // Arbitrary positive SP deltas are preserved verbatim without truncation/dropping
            int[] arbitraryDeltas = { 5, 7, 42, 135, 1250 };
            for (int i = 0; i < arbitraryDeltas.Length; i++)
                buffer.Push(arbitraryDeltas[i], HitFeedbackTier.Body);
            for (int i = 0; i < arbitraryDeltas.Length; i++)
                Assert.That(buffer.GetEntry(i).SpDelta, Is.EqualTo(arbitraryDeltas[i]));
            buffer.Clear();

            // Warmup + zero-alloc check
            buffer.Push(60, HitFeedbackTier.Body);
            buffer.Tick(0.016f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++)
            {
                buffer.Push(60, HitFeedbackTier.CriticalHead);
                buffer.Tick(0.05f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L), $"Expected 0 allocated bytes, got {afterBytes - beforeBytes}.");
        }
    }
}
