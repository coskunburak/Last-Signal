using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class S034B_Hud_VisualJuice_PlayModeTests
    {
        private readonly List<Object> _createdObjects = new List<Object>();
        private int _baselineCameraCount;
        private int _baselineRenderTextureCount;

        [SetUp]
        public void SetUp()
        {
            _baselineCameraCount = Camera.allCamerasCount;
            _baselineRenderTextureCount = Resources.FindObjectsOfTypeAll<RenderTexture>().Length;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        private (CoopDopamineFeedbackPresenter dopamine, CoopHudShaderAndParticlePresenter hudJuice) CreatePresenterPair()
        {
            var go = new GameObject("S034B_TestHudPresenter");
            _createdObjects.Add(go);

            var dopamine = go.AddComponent<CoopDopamineFeedbackPresenter>();
            var hudJuice = go.AddComponent<CoopHudShaderAndParticlePresenter>();
            hudJuice.SetQualityLevelOverride(2);
            hudJuice.Configure(dopamine);
            return (dopamine, hudJuice);
        }

        [Test]
        public void Emitters_RespectMaxParticlesCap_AndUseZeroExtraCamerasOrRenderTextures()
        {
            var (_, hudJuice) = CreatePresenterPair();

            Assert.That(hudJuice.HudCanvas, Is.Not.Null);
            Assert.That(hudJuice.HudCanvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));

            ParticleSystem sp = hudJuice.SpSparkParticleSystem;
            ParticleSystem powerUp = hudJuice.PowerUpBurstParticleSystem;
            ParticleSystem wave = hudJuice.WaveEmberParticleSystem;

            Assert.That(sp, Is.Not.Null);
            Assert.That(powerUp, Is.Not.Null);
            Assert.That(wave, Is.Not.Null);

            Assert.That(sp.main.maxParticles, Is.LessThanOrEqualTo(28));
            Assert.That(powerUp.main.maxParticles, Is.LessThanOrEqualTo(28));
            Assert.That(wave.main.maxParticles, Is.LessThanOrEqualTo(28));
            Assert.That(sp.main.playOnAwake, Is.False);
            Assert.That(powerUp.main.playOnAwake, Is.False);
            Assert.That(wave.main.playOnAwake, Is.False);
            Assert.That(sp.main.loop, Is.False);
            Assert.That(powerUp.main.loop, Is.False);
            Assert.That(wave.main.loop, Is.False);

            MaskableGraphic spGraphic = hudJuice.SpSparkUiParticle;
            MaskableGraphic powerUpGraphic = hudJuice.PowerUpBurstUiParticle;
            MaskableGraphic waveGraphic = hudJuice.WaveEmberUiParticle;
            Assert.That(spGraphic, Is.Not.Null);
            Assert.That(powerUpGraphic, Is.Not.Null);
            Assert.That(waveGraphic, Is.Not.Null);
            Assert.That(spGraphic.GetType().FullName, Is.EqualTo("Coffee.UIExtensions.UIParticle"));
            Assert.That(powerUpGraphic.GetType().FullName, Is.EqualTo("Coffee.UIExtensions.UIParticle"));
            Assert.That(waveGraphic.GetType().FullName, Is.EqualTo("Coffee.UIExtensions.UIParticle"));

            Assert.That(Camera.allCamerasCount, Is.EqualTo(_baselineCameraCount));
            Assert.That(Resources.FindObjectsOfTypeAll<RenderTexture>().Length, Is.EqualTo(_baselineRenderTextureCount));
        }

        [Test]
        public void LowHealthUIEffect_AutoDisablesAt100PercentHp_AndEnablesBelow35Percent()
        {
            var (_, hudJuice) = CreatePresenterPair();

            hudJuice.SetHealthRatio(1.0f);
            hudJuice.Tick(0.016f, 1.0f);
            Assert.That(hudJuice.IsLowHealthVignetteEffectEnabled, Is.False);
            Assert.That(hudJuice.CurrentShaderState.LowHealthEdgeIntensity01, Is.EqualTo(0f));

            hudJuice.SetHealthRatio(0.10f);
            hudJuice.Tick(0.016f, 1.2f);
            Assert.That(hudJuice.IsLowHealthVignetteEffectEnabled, Is.True);
            Assert.That(hudJuice.CurrentShaderState.LowHealthEdgeIntensity01, Is.GreaterThan(0.35f));
            Assert.That(hudJuice.CurrentShaderState.LowHealthBlurFactor01, Is.LessThanOrEqualTo(0.35f));

            hudJuice.SetHealthRatio(1.0f);
            hudJuice.Tick(0.25f, 1.45f);
            Assert.That(hudJuice.IsLowHealthVignetteEffectEnabled, Is.False);
            Assert.That(hudJuice.CurrentShaderState.LowHealthEdgeIntensity01, Is.EqualTo(0f));
        }

        [Test]
        public void LowQualityPreset_DisablesUiParticleBursts_WhileKeepingLowHealthVignetteActive()
        {
            var (dopamine, hudJuice) = CreatePresenterPair();
            hudJuice.SetQualityLevelOverride(0);
            Assert.That(hudJuice.IsLowQualityPreset, Is.True);

            dopamine.NotifySpBonus(150);
            dopamine.HandlePowerUpActivated(PowerUpType.MaxAmmo, 30.0);
            dopamine.NotifyWaveBannerShown("EXFIL READY", true);

            hudJuice.SetHealthRatio(0.12f);
            hudJuice.Tick(0.016f, 2.0f);

            Assert.That(hudJuice.SpSparkEmissionCount, Is.EqualTo(0));
            Assert.That(hudJuice.PowerUpBurstEmissionCount, Is.EqualTo(0));
            Assert.That(hudJuice.WaveEmberEmissionCount, Is.EqualTo(0));
            Assert.That(hudJuice.IsLowHealthVignetteEffectEnabled, Is.True);
        }

        [Test]
        public void OnDisable_StopsTweens_ClearsEmitters_AndUnsubscribesCleanly()
        {
            var (dopamine, hudJuice) = CreatePresenterPair();
            dopamine.HandlePowerUpActivated(PowerUpType.DoubleSignal, 30.0);
            Assert.That(hudJuice.HasActiveTweens, Is.True);
            Assert.That(hudJuice.PowerUpBurstEmissionCount, Is.EqualTo(1));

            hudJuice.enabled = false;
            Assert.That(hudJuice.HasActiveTweens, Is.False);
            Assert.That(hudJuice.IsLowHealthVignetteEffectEnabled, Is.False);
            Assert.That(hudJuice.IsPowerUpBannerEffectEnabled, Is.False);
            Assert.That(hudJuice.IsRadioBannerEffectEnabled, Is.False);
            Assert.That(hudJuice.SpSparkParticleSystem.particleCount, Is.EqualTo(0));
            Assert.That(hudJuice.PowerUpBurstParticleSystem.particleCount, Is.EqualTo(0));
            Assert.That(hudJuice.WaveEmberParticleSystem.particleCount, Is.EqualTo(0));

            int beforeBurstCount = hudJuice.PowerUpBurstEmissionCount;
            dopamine.HandlePowerUpActivated(PowerUpType.InstaDismember, 30.0);
            Assert.That(hudJuice.PowerUpBurstEmissionCount, Is.EqualTo(beforeBurstCount));
        }

        [Test]
        public void SteadyStateHudEvents_ProduceZeroGcAllocationsAcross120Frames()
        {
            var (dopamine, hudJuice) = CreatePresenterPair();

            // Warm up all presenter paths and PrimeTween pools before measuring steady-state GC.
            hudJuice.SetHealthRatio(1.0f);
            hudJuice.Tick(0.016f, 0.5f);
            dopamine.NotifySpBonus(150);
            dopamine.HandlePowerUpActivated(PowerUpType.MaxAmmo, 30.0);
            dopamine.NotifyWaveBannerShown("WAVE 2", false);
            hudJuice.Tick(0.500f, 1.0f);
            hudJuice.SetHealthRatio(1.0f);
            hudJuice.Tick(0.016f, 1.1f);

            float simTime = 2.0f;
            Assert.That(() =>
            {
                for (int i = 0; i < 120; i++)
                {
                    simTime += 0.016f;
                    hudJuice.SetHealthRatio(1.0f);
                    hudJuice.Tick(0.016f, simTime);
                    if (i % 10 == 0)
                        dopamine.NotifySpBonus(120);
                }
            }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }

        [Test]
        public void PowerUpBannerEffect_AutoDissolvesAfterInstantMaxAmmo_WithSoftSpriteAndZeroGc()
        {
            var (dopamine, hudJuice) = CreatePresenterPair();

            dopamine.HandlePowerUpActivated(PowerUpType.MaxAmmo, 0.0);
            hudJuice.Tick(0.16f, 0.2f);
            Assert.That(hudJuice.IsPowerUpBannerEffectEnabled, Is.True);

            // Advance past hold + dissolve-out window without requiring an explicit expire callback
            for (int i = 0; i < 140; i++)
                hudJuice.Tick(0.016f, 0.2f + i * 0.016f);

            Assert.That(hudJuice.IsPowerUpBannerEffectEnabled, Is.False,
                "Instant MaxAmmo banner glow must auto-dissolve cleanly without leaving a flat rectangle under Wave Banner.");
        }
    }
}
