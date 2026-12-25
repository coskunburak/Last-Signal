using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S032A_Hitmarker_KillChirp_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private AudioClip CreateSilentClip(string name, float durationSeconds = 0.16f)
        {
            int sampleRate = 22050;
            int samples = Mathf.Max(256, Mathf.RoundToInt(sampleRate * durationSeconds));
            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            _spawned.Add(clip);
            return clip;
        }

        private CoopAudioCatalogAsset CreateTestCatalog()
        {
            CoopAudioCatalogAsset catalog = ScriptableObject.CreateInstance<CoopAudioCatalogAsset>();
            _spawned.Add(catalog);

            catalog.BodyTickClips = new[] { CreateSilentClip("BodyTick", 0.06f) };
            catalog.ArmorClankClips = new[] { CreateSilentClip("ArmorClank", 0.09f) };
            catalog.HeadshotCrackClips = new[] { CreateSilentClip("HeadshotCrack", 0.12f) };
            catalog.KillChirpStandardClips = new[] { CreateSilentClip("KillChirpStd", 0.18f) };
            catalog.KillChirpHeadshotClips = new[] { CreateSilentClip("KillChirpHead", 0.19f) };
            catalog.MultiKillAccentClips = new[] { CreateSilentClip("MultiKillAccent", 0.22f) };

            catalog.HitBodyClips = catalog.BodyTickClips;
            catalog.HitArmorClips = catalog.ArmorClankClips;
            catalog.HitCriticalClips = catalog.HeadshotCrackClips;
            catalog.HitKillClips = catalog.KillChirpStandardClips;

            return catalog;
        }

        private (CoopPriorityAudioDirector director, GameObject host) CreateDirectorHost(CoopAudioCatalogAsset catalog)
        {
            var listenerGo = new GameObject("S032ATestListener");
            _spawned.Add(listenerGo);
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
                listenerGo.AddComponent<AudioListener>();

            var host = new GameObject("S032ATestDirector");
            _spawned.Add(host);
            var director = host.AddComponent<CoopPriorityAudioDirector>();
            director.Configure(catalog, listenerGo.transform);
            return (director, host);
        }

        [UnityTest]
        public IEnumerator CombatFeedbackPlan_PlaysNonSpatialPriority16Voices_AndLayersHeadshotKillChirp()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, _) = CreateDirectorHost(catalog);
            yield return null;

            var domain = new CombatFeedbackAudioDomain();
            HitAudioDispatchPlan plan = domain.EvaluateHit(
                simTime: 1.0f,
                isHeadshot: true,
                isArmor: false,
                isKill: true,
                deterministicSeed: 42u);

            Assert.That(director.PlayCombatFeedbackPlan(in plan, 42u), Is.True);
            Assert.That(director.Allocator.Capacity, Is.EqualTo(68));

            int primarySlot = director.LastCombatPrimarySlotIndex;
            int secondarySlot = director.LastCombatSecondarySlotIndex;

            Assert.That(primarySlot, Is.InRange(24, 27));
            Assert.That(secondarySlot, Is.InRange(24, 27));
            Assert.That(secondarySlot, Is.Not.EqualTo(primarySlot));

            AudioSource primarySource = director.GetSlotSource(primarySlot);
            AudioSource secondarySource = director.GetSlotSource(secondarySlot);

            Assert.That(primarySource.spatialBlend, Is.EqualTo(0f));
            Assert.That(primarySource.bypassReverbZones, Is.True);
            Assert.That(primarySource.priority, Is.EqualTo(16));
            Assert.That(primarySource.clip, Is.EqualTo(catalog.HeadshotCrackClips[0]));

            Assert.That(secondarySource.spatialBlend, Is.EqualTo(0f));
            Assert.That(secondarySource.bypassReverbZones, Is.True);
            Assert.That(secondarySource.priority, Is.EqualTo(16));
            Assert.That(secondarySource.clip, Is.EqualTo(catalog.KillChirpHeadshotClips[0]));
        }

        [UnityTest]
        public IEnumerator KillChirp_EngagesTransientKillDucking_WithoutSuppressingThreatCritical()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, _) = CreateDirectorHost(catalog);
            yield return null;

            AudioClip threatClip = CreateSilentClip("Threat", 0.8f);
            AudioClip weaponClip = CreateSilentClip("Weapon", 0.8f);
            AudioClip ambClip = CreateSilentClip("Ambience", 0.8f);

            Assert.That(director.PlayClip(AudioPriorityTier.ThreatCritical, threatClip, Vector3.forward * 4f, true, 0.90f, 1f, 0f, 0.8f, "Threat"), Is.True);
            int threatSlot = director.LastPlayedSlotIndex;

            Assert.That(director.PlayClip(AudioPriorityTier.WeaponsPlayer, weaponClip, Vector3.zero, true, 0.80f, 1f, 0f, 0.8f, "Weapon"), Is.True);
            int weaponSlot = director.LastPlayedSlotIndex;

            Assert.That(director.PlayClip(AudioPriorityTier.AmbienceFoley, ambClip, Vector3.zero, false, 0.80f, 1f, 0f, 0.8f, "Amb"), Is.True);
            int ambSlot = director.LastPlayedSlotIndex;

            var domain = new CombatFeedbackAudioDomain();
            HitAudioDispatchPlan killPlan = domain.EvaluateHit(director.SimTime, isHeadshot: false, isArmor: false, isKill: true, deterministicSeed: 7u);
            Assert.That(director.PlayCombatFeedbackPlan(in killPlan, 7u), Is.True);
            Assert.That(director.IsKillDuckingActive, Is.True);

            // Step past 10ms attack into 75ms hold window
            director.StepSimulation(0.020f);
            Assert.That(director.CurrentKillDuckWeaponsDb, Is.EqualTo(AudioBusPriorityConfig.KillDuckWeaponsDb).Within(0.05f));
            Assert.That(director.CurrentKillDuckAmbienceDb, Is.EqualTo(AudioBusPriorityConfig.KillDuckAmbienceDb).Within(0.05f));

            // ThreatCritical stays untouched at 0.90f while Weapons and Ambience dip
            Assert.That(director.GetSlotSource(threatSlot).volume, Is.EqualTo(0.90f).Within(0.01f));
            Assert.That(director.GetSlotSource(weaponSlot).volume, Is.LessThan(0.80f * AudioBusPriorityConfig.DbToLinearGain(-2.0f)));
            Assert.That(director.GetSlotSource(ambSlot).volume, Is.LessThan(0.80f * AudioBusPriorityConfig.DbToLinearGain(-6.0f)));

            // Step past 10ms attack + 75ms hold + 140ms release -> kill ducking releases cleanly
            director.StepSimulation(0.250f);
            Assert.That(director.IsKillDuckingActive, Is.False);
            Assert.That(director.CurrentKillDuckWeaponsDb, Is.EqualTo(0f).Within(0.001f));
            Assert.That(director.CurrentKillDuckAmbienceDb, Is.EqualTo(0f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator NullSafeFallback_AndAudioPreferencesMute_WorkWithoutExceptions()
        {
            CoopAudioCatalogAsset fallbackCatalog = ScriptableObject.CreateInstance<CoopAudioCatalogAsset>();
            _spawned.Add(fallbackCatalog);
            fallbackCatalog.HitKillClips = new[] { CreateSilentClip("LegacyKillFallback", 0.16f) };
            fallbackCatalog.HitCriticalClips = new[] { CreateSilentClip("LegacyCritFallback", 0.14f) };

            var (director, _) = CreateDirectorHost(fallbackCatalog);
            yield return null;

            var domain = new CombatFeedbackAudioDomain();
            HitAudioDispatchPlan killPlan = domain.EvaluateHit(0.5f, isHeadshot: true, isArmor: false, isKill: true, deterministicSeed: 99u);
            Assert.That(director.PlayCombatFeedbackPlan(in killPlan, 99u), Is.True);
            Assert.That(director.GetSlotSource(director.LastCombatSecondarySlotIndex).clip, Is.EqualTo(fallbackCatalog.HitKillClips[0]));

            bool hadMaster = PlayerPrefs.HasKey(CoopPriorityAudioDirector.MasterVolumePrefKey);
            float prevMaster = PlayerPrefs.GetFloat(CoopPriorityAudioDirector.MasterVolumePrefKey, 1f);
            try
            {
                PlayerPrefs.SetFloat(CoopPriorityAudioDirector.MasterVolumePrefKey, 0f);
                HitAudioDispatchPlan mutedPlan = domain.EvaluateHit(1.0f, isHeadshot: false, isArmor: false, isKill: true, deterministicSeed: 100u);
                Assert.That(director.PlayCombatFeedbackPlan(in mutedPlan, 100u), Is.False);
            }
            finally
            {
                if (hadMaster)
                    PlayerPrefs.SetFloat(CoopPriorityAudioDirector.MasterVolumePrefKey, prevMaster);
                else
                    PlayerPrefs.DeleteKey(CoopPriorityAudioDirector.MasterVolumePrefKey);
            }

            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator MultiKillCadence_LayersMultiKillAccentWithinSafetyCeiling()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, host) = CreateDirectorHost(catalog);
            var presenter = host.AddComponent<CoopWeaponAudioPresenter>();
            presenter.Configure(director, catalog);
            yield return null;

            presenter.OnWeaponHitConfirmed(HitFeedbackTier.KillOrDismember, HitZoneKind.Torso, Vector3.forward * 4f, Vector3.back, false, 60, OverclockTier.Tier0);
            director.StepSimulation(0.20f);
            presenter.OnWeaponHitConfirmed(HitFeedbackTier.KillOrDismember, HitZoneKind.Head, Vector3.forward * 4f, Vector3.back, false, 130, OverclockTier.Tier0);

            Assert.That(presenter.MultiKillAccentCount, Is.EqualTo(1));
            Assert.That(director.LastCombatAccentSlotIndex, Is.InRange(24, 27));

            float ceilingLinear = AudioBusPriorityConfig.DbToLinearGain(AudioBusPriorityConfig.CombatFeedbackSafetyCeilingDb);
            for (int slot = 24; slot <= 27; slot++)
            {
                AudioSource src = director.GetSlotSource(slot);
                Assert.That(src.volume, Is.LessThanOrEqualTo(ceilingLinear + 0.0001f));
            }
        }

        [UnityTest]
        public IEnumerator HitmarkerPresenter_PrimeTweenPunch_StopsOnDisable_And120FramesAllocateZeroBytes()
        {
            var go = new GameObject("S032AHitmarkerHost");
            _spawned.Add(go);
            var presenter = go.AddComponent<CoopHitmarkerPresenter>();
            yield return null;

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec m9 = catalog.GetBallistics(new WeaponId("wpn_m9_9mm"));

            // Verify PrimeTween 2-stage punch drives HitmarkerScale + micro-kick on headshot kill
            presenter.NotifyHit(HitFeedbackTier.KillOrDismember, isHeadshot: true);
            Assert.That(presenter.HasActiveTweens, Is.True);
            Assert.That(presenter.ActiveHitWasHeadshot, Is.True);

            yield return new WaitForSeconds(0.04f);
            Assert.That(presenter.HitmarkerScale, Is.GreaterThan(1.05f));
            Assert.That(presenter.KillRingScale, Is.GreaterThan(1.02f));

            // OnDisable must cleanly stop all active PrimeTween handles
            go.SetActive(false);
            Assert.That(presenter.HasActiveTweens, Is.False);
            go.SetActive(true);
            yield return null;

            // Warmup all 4 tiers & toast pool so PrimeTweenManager + caches are initialized
            HitFeedbackTier[] warmupTiers =
            {
                HitFeedbackTier.Body,
                HitFeedbackTier.ArmorDeflect,
                HitFeedbackTier.CriticalHead,
                HitFeedbackTier.KillOrDismember
            };
            for (int i = 0; i < warmupTiers.Length; i++)
            {
                presenter.NotifyHit(warmupTiers[i], isHeadshot: i >= 2);
                presenter.NotifySpAwarded(100, warmupTiers[i]);
                presenter.TickFeedback(1f / 60f, m9, false, false, 0f, 4f, false, true);
            }
            yield return null;
            presenter.ResetAllFeedback();

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 120; f++)
            {
                if ((f % 8) == 0)
                {
                    HitFeedbackTier tier = warmupTiers[(f / 8) % warmupTiers.Length];
                    presenter.NotifyHit(tier, isHeadshot: tier == HitFeedbackTier.CriticalHead || tier == HitFeedbackTier.KillOrDismember);
                    presenter.NotifySpAwarded(100, tier);
                }

                presenter.TickFeedback(1f / 60f, m9, false, false, 0f, 4f, false, true);
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "120 steady-state hitmarker cycles with PrimeTween must allocate 0 bytes.");
        }
    }
}
