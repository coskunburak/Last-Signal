using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using TMPEffects.Components;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S034C_Kinetic_Callout_PlayModeTests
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
            if (obj != null)
                _created.Add(obj);
            return obj;
        }

        private TMP_FontAsset CreateNotoFontAsset()
        {
            Assert.That(TMP_Settings.GetSettings(), Is.Not.Null,
                "TMP Essential Resources must be imported (Assets/TextMesh Pro/Resources/TMP Settings.asset) before running TMP PlayMode tests.");
            string fontPath = Path.GetFullPath("Assets/Noto_Sans/static/NotoSans-Bold.ttf");
            Assert.That(File.Exists(fontPath), Is.True, $"Expected Noto Sans font at {fontPath}");
            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                fontPath,
                0,
                48,
                6,
                GlyphRenderMode.SDFAA,
                1024,
                1024);
            Assert.That(fontAsset, Is.Not.Null);
            Track(fontAsset);
            if (fontAsset.material != null)
                Track(fontAsset.material);
            if (fontAsset.atlasTexture != null)
                Track(fontAsset.atlasTexture);
            return fontAsset;
        }

        private (
            CoopKineticCalloutPresenter presenter,
            TextMeshProUGUI tmpText,
            TMPAnimator animator,
            TMPWriter writer,
            CanvasGroup canvasGroup,
            TMP_FontAsset fontAsset) CreateFullTmpPresenter()
        {
            TMP_FontAsset fontAsset = CreateNotoFontAsset();

            var canvasGo = Track(new GameObject("S034C_TestCanvas"));
            canvasGo.AddComponent<Canvas>();

            var bannerGo = Track(new GameObject("S034C_CalloutBanner"));
            bannerGo.transform.SetParent(canvasGo.transform, false);

            var canvasGroup = bannerGo.AddComponent<CanvasGroup>();
            var tmpText = bannerGo.AddComponent<TextMeshProUGUI>();
            tmpText.font = fontAsset;

            var animator = bannerGo.AddComponent<TMPAnimator>();
            var writer = bannerGo.AddComponent<TMPWriter>();
            var presenter = bannerGo.AddComponent<CoopKineticCalloutPresenter>();

            presenter.Configure(tmpText, animator, writer, canvasGroup, fontAsset);
            return (presenter, tmpText, animator, writer, canvasGroup, fontAsset);
        }

        [Test]
        public void PriorityPreemption_ExfilCriticalPreemptsKillStreakImmediately()
        {
            var (presenter, tmpText, animator, _, _, _) = CreateFullTmpPresenter();

            presenter.PushMultiKill(3);
            Assert.That(presenter.Domain.Active.Priority, Is.EqualTo(CalloutPriority.KillStreak));
            Assert.That(presenter.ActiveDisplayText, Is.EqualTo("<jump>TRIPLE KILL</jump>"));
            Assert.That(animator.enabled, Is.True);

            presenter.PushExfilSiegeActive();
            Assert.That(presenter.Domain.Active.Priority, Is.EqualTo(CalloutPriority.ExfilCritical));
            Assert.That(presenter.ActiveDisplayText, Does.Contain("EXFIL SIEGE ACTIVE"));
            Assert.That(tmpText.text, Does.Contain("EXFIL SIEGE ACTIVE"));
            Assert.That(animator.enabled, Is.True);
        }

        [Test]
        public void IdleState_AutoDisablesTMPAnimatorForZeroIdleCpu()
        {
            var (presenter, _, animator, writer, canvasGroup, _) = CreateFullTmpPresenter();

            Assert.That(animator.enabled, Is.False, "TMPAnimator must start disabled when idle.");
            Assert.That(writer.enabled, Is.False, "TMPWriter must start disabled when idle.");
            Assert.That(canvasGroup.alpha, Is.EqualTo(0f).Within(0.001f));

            presenter.PushPowerUp(PowerUpType.InstaDismember, holdSeconds: 0.5f);
            Assert.That(animator.enabled, Is.True, "TMPAnimator must enable when kinetic callout is active.");

            float t = 0f;
            for (int i = 0; i < 60; i++)
            {
                t += 0.02f;
                presenter.TickCallout(0.02f, t);
            }

            Assert.That(presenter.Domain.HasActive, Is.False);
            Assert.That(animator.enabled, Is.False, "TMPAnimator must auto-disable once fade-out completes.");
            Assert.That(writer.enabled, Is.False);
            Assert.That(canvasGroup.alpha, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void ReducedMotion_ImmediatelySwitchesToPlainTextAndDisablesTMPAnimator()
        {
            var (presenter, tmpText, animator, writer, _, _) = CreateFullTmpPresenter();

            presenter.PushPowerUp(PowerUpType.InstaDismember, holdSeconds: 2.0f);
            Assert.That(presenter.ActiveDisplayText, Does.Contain("<shake"));
            Assert.That(animator.enabled, Is.True);

            presenter.ReducedMotion = true;

            Assert.That(presenter.ActiveDisplayText, Is.EqualTo("INSTA-DISMEMBER!"));
            Assert.That(tmpText.text, Is.EqualTo("INSTA-DISMEMBER!"));
            Assert.That(animator.enabled, Is.False, "ReducedMotion must immediately disable TMPAnimator.");
            Assert.That(writer.enabled, Is.False);

            presenter.PushWaveTransition(15, holdSeconds: 2.0f);
            Assert.That(presenter.ActiveDisplayText, Is.EqualTo("WAVE 15"));
            Assert.That(animator.enabled, Is.False);
        }

        [Test]
        public void RadioTypewriterBeep_ThrottlesAudioToAtLeast60Milliseconds()
        {
            var (presenter, _, _, _, _, _) = CreateFullTmpPresenter();

            Assert.That(presenter.TryTriggerRadioBeep(1.000f), Is.True);
            Assert.That(presenter.TryTriggerRadioBeep(1.015f), Is.False);
            Assert.That(presenter.TryTriggerRadioBeep(1.045f), Is.False);
            Assert.That(presenter.TryTriggerRadioBeep(1.061f), Is.True);
            Assert.That(presenter.TryTriggerRadioBeep(1.090f), Is.False);
            Assert.That(presenter.TryTriggerRadioBeep(1.125f), Is.True);

            Assert.That(presenter.RadioBeepTriggerCount, Is.EqualTo(3));
        }

        [Test]
        public void EventRouting_DopaminePowerUpWaveAndMultiKill_OrderByPriorityWithoutOverlap()
        {
            var (presenter, _, _, _, _, _) = CreateFullTmpPresenter();

            var mgrGo = Track(new GameObject("S034C_PowerUpMgr"));
            var powerUpMgr = mgrGo.AddComponent<CoopPowerUpManager>();
            powerUpMgr.Initialize(null, null, 2026);

            var dopamineGo = Track(new GameObject("S034C_Dopamine"));
            var dopamine = dopamineGo.AddComponent<CoopDopamineFeedbackPresenter>();
            dopamine.Configure(powerUpMgr, null);

            presenter.Configure(
                presenter.GetComponent<TMP_Text>(),
                presenter.GetComponent<TMPAnimator>(),
                presenter.GetComponent<TMPWriter>(),
                presenter.GetComponent<CanvasGroup>(),
                dopaminePresenter: dopamine);

            dopamine.NotifyMultiKill(2);
            powerUpMgr.ActivatePowerUp(PowerUpType.MaxAmmo);
            dopamine.NotifyWaveTransition(15);

            Assert.That(presenter.Domain.Active.Priority, Is.EqualTo(CalloutPriority.WaveTransition));
            Assert.That(presenter.ActiveDisplayText, Is.EqualTo("<wave amp=3 uppd=0.25 dnpd=0.25>WAVE 15</wave>"));

            presenter.TickCallout(2.05f, 2.05f);
            Assert.That(presenter.Domain.Active.Priority, Is.EqualTo(CalloutPriority.PowerUp));
            Assert.That(presenter.ActiveDisplayText, Is.EqualTo("<jump>MAX AMMO</jump>"));
        }

        [Test]
        public void NotoSansFontAsset_SupportsAllTurkishAndEnglishGlyphs()
        {
            TMP_FontAsset fontAsset = CreateNotoFontAsset();
            bool supported = CoopKineticCalloutPresenter.VerifyFontSupportsTurkishAndEnglish(fontAsset, out string missing);

            Assert.That(supported, Is.True, $"Missing Turkish/English glyphs on Noto Sans: '{missing}'");
            Assert.That(string.IsNullOrEmpty(missing), Is.True);
        }

        [Test]
        public void OnDisable_StopsPrimeTweensDisablesAnimatorAndClearsQueue()
        {
            var (presenter, _, animator, writer, canvasGroup, _) = CreateFullTmpPresenter();

            presenter.PushWaveTransition(7, holdSeconds: 2.0f);
            presenter.PushPowerUp(PowerUpType.DoubleSignal, holdSeconds: 1.6f);
            Assert.That(animator.enabled, Is.True);
            Assert.That(presenter.Domain.QueuedCount, Is.EqualTo(1));

            presenter.gameObject.SetActive(false);

            Assert.That(animator.enabled, Is.False);
            Assert.That(writer.enabled, Is.False);
            Assert.That(presenter.Domain.HasActive, Is.False);
            Assert.That(presenter.Domain.QueuedCount, Is.EqualTo(0));
            Assert.That(canvasGroup.alpha, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void SteadyState_60ConsecutiveCalloutTransitions_AndFrameTicks_ZeroManagedGc()
        {
            var go = Track(new GameObject("S034C_GcPresenter"));
            var canvasGroup = go.AddComponent<CanvasGroup>();
            var presenter = go.AddComponent<CoopKineticCalloutPresenter>();
            presenter.Configure(null, null, null, canvasGroup);

            float simTime = 0f;
            MeasureTransitionsAllocatedBytes(presenter, 8, ref simTime);

            long transitionsAllocated = MeasureTransitionsAllocatedBytes(presenter, 60, ref simTime);

            Assert.That(transitionsAllocated, Is.EqualTo(0L),
                $"Expected 0 B steady-state GC across 60 consecutive callout transitions, got {transitionsAllocated} B.");

            var (tmpPresenter, _, _, _, _, _) = CreateFullTmpPresenter();
            tmpPresenter.PushWaveTransition(12, holdSeconds: 5.0f);
            float tickTime = 1.0f;
            MeasureTicksAllocatedBytes(tmpPresenter, 15, ref tickTime);

            long ticksAllocated = MeasureTicksAllocatedBytes(tmpPresenter, 60, ref tickTime);

            Assert.That(ticksAllocated, Is.EqualTo(0L),
                $"Expected 0 B/frame steady-state GC during active TMP callout ticks, got {ticksAllocated} B.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureTransitionsAllocatedBytes(
            CoopKineticCalloutPresenter presenter,
            int iterations,
            ref float simTime)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            RunTransitionLoop(presenter, iterations, ref simTime);
            long after = GC.GetAllocatedBytesForCurrentThread();
            return after - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunTransitionLoop(
            CoopKineticCalloutPresenter presenter,
            int iterations,
            ref float simTime)
        {
            for (int i = 0; i < iterations; i++)
            {
                int mode = i % 5;
                if (mode == 0)
                    presenter.PushPowerUp(PowerUpType.InstaDismember, holdSeconds: 0.05f);
                else if (mode == 1)
                    presenter.PushWaveTransition((i % 99) + 1, holdSeconds: 0.05f);
                else if (mode == 2)
                    presenter.PushRelayNodeOnline((i % 3) + 1, holdSeconds: 0.05f);
                else if (mode == 3)
                    presenter.PushExfilSiegeActive(holdSeconds: 0.05f);
                else
                    presenter.PushMultiKill((i % 3) + 2, holdSeconds: 0.05f);

                simTime += 0.06f;
                presenter.TickCallout(0.06f, simTime);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureTicksAllocatedBytes(
            CoopKineticCalloutPresenter presenter,
            int frames,
            ref float tickTime)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            RunTickLoop(presenter, frames, ref tickTime);
            long after = GC.GetAllocatedBytesForCurrentThread();
            return after - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunTickLoop(
            CoopKineticCalloutPresenter presenter,
            int frames,
            ref float tickTime)
        {
            for (int f = 0; f < frames; f++)
            {
                tickTime += 0.016f;
                presenter.TickCallout(0.016f, tickTime);
            }
        }
    }
}
