using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S032F_Dopamine_Score_PowerUp_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private (CoopDopamineFeedbackPresenter dopamine, CoopPowerUpManager powerUpMgr) CreatePresenterWithManager()
        {
            var mgrGo = Track(new GameObject("S032F_PowerUpMgr"));
            var mgr = mgrGo.AddComponent<CoopPowerUpManager>();
            mgr.Initialize(null, null, 2026);

            var presGo = Track(new GameObject("S032F_DopaminePresenter"));
            var dopamine = presGo.AddComponent<CoopDopamineFeedbackPresenter>();
            dopamine.Configure(mgr, null);
            return (dopamine, mgr);
        }

        [Test]
        public void PowerUpActivated_TriggersRadialEdgeVignetteAndBanner_AndAutoClearsToZero()
        {
            var (dopamine, mgr) = CreatePresenterWithManager();

            Texture2D vignette = dopamine.VignetteTexture;
            Assert.That(vignette, Is.Not.Null);
            Assert.That(vignette.width, Is.EqualTo(CoopDopamineFeedbackPresenter.VignetteTextureSize));
            Assert.That(vignette.height, Is.EqualTo(CoopDopamineFeedbackPresenter.VignetteTextureSize));
            Color centerPixel = vignette.GetPixel(32, 32);
            Color cornerPixel = vignette.GetPixel(0, 0);
            Assert.That(centerPixel.a, Is.EqualTo(0f).Within(0.001f), "Vignette center must be 100% clear so crosshair is unobstructed.");
            Assert.That(cornerPixel.a, Is.GreaterThan(0.5f));

            mgr.ActivatePowerUp(PowerUpType.MaxAmmo);
            Assert.That(dopamine.LastActivatedPowerUp, Is.EqualTo(PowerUpType.MaxAmmo));
            Assert.That(dopamine.ActiveBannerText, Is.EqualTo("MAX AMMO"));
            Assert.That(dopamine.HasActiveTweens, Is.True);

            float t = 0f;
            float peakSeen = 0f;
            for (int i = 0; i < 20; i++)
            {
                t += 0.02f;
                dopamine.TickFeedback(0.02f, t);
                if (dopamine.ActiveVignetteAlpha > peakSeen)
                    peakSeen = dopamine.ActiveVignetteAlpha;
            }

            Assert.That(peakSeen, Is.GreaterThan(0.15f));
            Assert.That(peakSeen, Is.LessThanOrEqualTo(0.32f));
            Assert.That(dopamine.ActiveVignetteAlpha, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void SimultaneousPowerUpPickups_InterruptsAndTransitionsCleanly_AndRespectsReducedFlash()
        {
            var (dopamine, mgr) = CreatePresenterWithManager();
            dopamine.ReducedFlash = true;

            mgr.ActivatePowerUp(PowerUpType.MaxAmmo);
            mgr.ActivatePowerUp(PowerUpType.InstaDismember);

            Assert.That(dopamine.LastActivatedPowerUp, Is.EqualTo(PowerUpType.InstaDismember));
            Assert.That(dopamine.ActiveBannerText, Is.EqualTo("INSTA-DISMEMBER"));
            Assert.That(dopamine.PowerUpActivationCount, Is.EqualTo(2));

            float t = 0f;
            float peakSeen = 0f;
            for (int i = 0; i < 18; i++)
            {
                t += 0.02f;
                dopamine.TickFeedback(0.02f, t);
                if (dopamine.ActiveVignetteAlpha > peakSeen)
                    peakSeen = dopamine.ActiveVignetteAlpha;
            }

            Assert.That(peakSeen, Is.GreaterThan(0.05f));
            Assert.That(peakSeen, Is.LessThanOrEqualTo(PowerUpFeedbackDomain.ReducedFlashMaxAlpha + 0.001f));
        }

        [Test]
        public void OnDisable_StopsAllPrimeTweenHandles_AndUnsubscribesCleanly()
        {
            var (dopamine, mgr) = CreatePresenterWithManager();
            dopamine.SyncAuthoritativeSp(500, immediate: true);
            dopamine.SyncAuthoritativeSp(1000, immediate: false);
            mgr.ActivatePowerUp(PowerUpType.DoubleSignal);

            Assert.That(dopamine.HasActiveTweens, Is.True);

            dopamine.gameObject.SetActive(false);

            Assert.That(dopamine.HasActiveTweens, Is.False);
            Assert.That(dopamine.ActiveVignetteAlpha, Is.EqualTo(0f));
            Assert.That(dopamine.ActiveBannerAlpha, Is.EqualTo(0f));

            int countBefore = dopamine.PowerUpActivationCount;
            mgr.ActivatePowerUp(PowerUpType.PowerSurge);
            Assert.That(dopamine.PowerUpActivationCount, Is.EqualTo(countBefore));
        }

        [Test]
        public void HitmarkerScoreStream_PreCachesStandardDoubleAndSpendLabels_AndAssignsEventKind()
        {
            var go = Track(new GameObject("S032F_Hitmarker"));
            var hitmarker = go.AddComponent<CoopHitmarkerPresenter>();

            Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(10), Is.EqualTo("+10 SP"));
            Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(20), Is.EqualTo("+20 SP"));
            Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(115), Is.EqualTo("+115 SP"));
            Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(230), Is.EqualTo("+230 SP"));
            Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(-500), Is.EqualTo("-500 SP"));
            Assert.That(CoopDopamineFeedbackPresenter.GetCachedSecondsLabel(20f), Is.EqualTo("20s"));
            Assert.That(CoopDopamineFeedbackPresenter.GetCachedSecondsLabel(0f), Is.EqualTo("0s"));

            hitmarker.NotifySpAwarded(10, HitFeedbackTier.Body, ScoreEventKind.BulletHit, isDoubleSignal: false);
            hitmarker.NotifySpAwarded(230, HitFeedbackTier.CriticalHead, ScoreEventKind.HeadshotKill, isDoubleSignal: true);

            Assert.That(hitmarker.ActiveSpToastCount, Is.EqualTo(2));
            bool sawDoubleHeadshot = false;
            for (int i = 0; i < hitmarker.ToastBuffer.Capacity; i++)
            {
                FloatingSpToastEntry e = hitmarker.ToastBuffer.GetEntry(i);
                if (e.Active && e.EventKind == ScoreEventKind.HeadshotKill && e.IsDoubleSignal && e.SpDelta == 230)
                    sawDoubleHeadshot = true;
            }
            Assert.That(sawDoubleHeadshot, Is.True);
        }

        [Test]
        public void SteadyState_RapidScoreStreamAndPowerUpPickups_AllocatesZeroBytes()
        {
            var (dopamine, mgr) = CreatePresenterWithManager();
            var hitGo = Track(new GameObject("S032F_SteadyHitmarker"));
            var hitmarker = hitGo.AddComponent<CoopHitmarkerPresenter>();

            // Warmup all code paths before measuring GC.
            dopamine.SyncAuthoritativeSp(500, immediate: true);
            for (int w = 0; w < 20; w++)
            {
                int sp = 500 + (w + 1) * 20;
                dopamine.SyncAuthoritativeSp(sp);
                dopamine.TickFeedback(0.016f, w * 0.016f);
                hitmarker.NotifySpAwarded(10, HitFeedbackTier.Body, ScoreEventKind.BulletHit, false);
                hitmarker.ToastBuffer.Tick(0.016f);
            }
            mgr.ActivatePowerUp(PowerUpType.DoubleSignal);
            for (int w = 0; w < 25; w++)
                dopamine.TickFeedback(0.02f, 1.0f + w * 0.02f);

            int currentSp = 1000;
            dopamine.SyncAuthoritativeSp(currentSp, immediate: true);
            hitmarker.ResetAllFeedback();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

            float simTime = 5.0f;
            for (int i = 0; i < 120; i++)
            {
                simTime += 0.016f;
                if (i % 4 == 0)
                {
                    bool isHeadshotKill = (i % 16) == 0;
                    int delta = isHeadshotKill ? 230 : 20;
                    currentSp += delta;
                    dopamine.SyncAuthoritativeSp(currentSp);
                    hitmarker.NotifySpAwarded(
                        delta,
                        isHeadshotKill ? HitFeedbackTier.CriticalHead : HitFeedbackTier.Body,
                        isHeadshotKill ? ScoreEventKind.HeadshotKill : ScoreEventKind.BulletHit,
                        isDoubleSignal: true);
                }

                if (i == 40)
                    mgr.ActivatePowerUp(PowerUpType.MaxAmmo);
                else if (i == 80)
                    mgr.ActivatePowerUp(PowerUpType.InstaDismember);

                dopamine.TickFeedback(0.016f, simTime);
                hitmarker.ToastBuffer.Tick(0.016f);
            }

            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;
            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B GC across rapid score stream + Power-Up pickups, got {allocated} B.");
        }
    }
}
