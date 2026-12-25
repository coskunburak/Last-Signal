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
    public sealed class CoopDamageAudioPlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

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

        [UnityTest]
        public IEnumerator AudioDuckingDriver_HeavyHit_DropsTo1400HzRecoversTo22000Hz_AndOnDisableRestoresImmediately()
        {
            (CoopPlayerDamageFeedbackBridge bridge, _, CoopAudioDuckingDriver duck, AudioLowPassFilter filter) =
                CreateAudioTestRig();
            yield return null;

            Assert.That(filter.cutoffFrequency, Is.EqualTo(AudioDuckingState.NormalCutoffHz).Within(1f));

            duck.SetHealthRatio(0.75f);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 30f, 0f, 30f, 0.75f, false);
            duck.TickDucking(0.03f);

            Assert.That(duck.IsShockDuckActive, Is.True);
            Assert.That(filter.cutoffFrequency, Is.EqualTo(AudioDuckingState.HeavyHitCutoffHz).Within(25f));

            for (int i = 0; i < 10; i++)
                duck.TickDucking(0.04f);

            Assert.That(duck.IsShockDuckActive, Is.False);
            Assert.That(filter.cutoffFrequency, Is.EqualTo(AudioDuckingState.NormalCutoffHz).Within(25f));

            // Mid-duck OnDisable immediately restores 22000 Hz
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 30f, 0f, 30f, 0.45f, false);
            duck.TickDucking(0.03f);
            Assert.That(filter.cutoffFrequency, Is.LessThan(5000f));

            duck.gameObject.SetActive(false);
            Assert.That(filter.cutoffFrequency, Is.EqualTo(AudioDuckingState.NormalCutoffHz).Within(1f));
        }

        [UnityTest]
        public IEnumerator AudioDuckingDriver_CriticalLowHp_DucksToward3800Hz_AndHealRestores22000Hz()
        {
            (_, _, CoopAudioDuckingDriver duck, AudioLowPassFilter filter) = CreateAudioTestRig();
            yield return null;

            duck.SetHealthRatio(0.01f);
            for (int i = 0; i < 30; i++)
                duck.TickDucking(0.05f);
            Assert.That(filter.cutoffFrequency, Is.LessThan(5000f));

            duck.SetHealthRatio(0.85f);
            for (int i = 0; i < 40; i++)
                duck.TickDucking(0.05f);
            Assert.That(filter.cutoffFrequency, Is.EqualTo(AudioDuckingState.NormalCutoffHz).Within(25f));
        }

        [UnityTest]
        public IEnumerator DamageAudioController_LayersArmorFleshVocalCooldownAndHeartbeatLoop()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopDamageAudioController audioCtrl, _, _) = CreateAudioTestRig();
            yield return null;

            // 1. Armor-only hit -> Armor layer + Vocal effort
            audioCtrl.SetHealthRatio(1.0f);
            bridge.ReportAuthoritativeDamage(new Vector3(-2f, 0f, 0f), 20f, 20f, 0f, 1.0f, false);
            Assert.That(audioCtrl.ArmorImpactsPlayedCount, Is.EqualTo(1));
            Assert.That(audioCtrl.FleshImpactsPlayedCount, Is.EqualTo(0));
            Assert.That(audioCtrl.VocalEffortsPlayedCount, Is.EqualTo(1));

            // 2. Rapid follow-up within 0.60s cooldown -> Flesh layer plays, Vocal effort is gated
            audioCtrl.SetHealthRatio(0.25f);
            bridge.ReportAuthoritativeDamage(new Vector3(2f, 0f, 0f), 25f, 0f, 25f, 0.25f, false);
            Assert.That(audioCtrl.FleshImpactsPlayedCount, Is.EqualTo(1));
            Assert.That(audioCtrl.VocalEffortsPlayedCount, Is.EqualTo(1));

            // 3. Low-HP (25%) fades heartbeat loop in
            for (int i = 0; i < 15; i++)
                audioCtrl.TickAudio(0.04f);
            Assert.That(audioCtrl.HeartbeatVolume, Is.GreaterThan(0.15f));

            // 4. Heal above 35% fades heartbeat out cleanly
            audioCtrl.SetHealthRatio(0.80f);
            for (int i = 0; i < 20; i++)
                audioCtrl.TickAudio(0.04f);
            Assert.That(audioCtrl.HeartbeatVolume, Is.EqualTo(0f).Within(0.001f));
            Assert.That(audioCtrl.IsHeartbeatActive, Is.False);
        }

        [UnityTest]
        public IEnumerator DamageAudioAndDucking_RemotePlayer_NeverTriggersLocalEffects()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopDamageAudioController audioCtrl, CoopAudioDuckingDriver duck, AudioLowPassFilter filter) =
                CreateAudioTestRig();
            yield return null;

            bridge.SetSimulatedRemoteForTesting(true);
            audioCtrl.SetHealthRatio(0.15f);
            duck.SetHealthRatio(0.15f);

            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 35f, 10f, 25f, 0.15f, true);
            audioCtrl.TickAudio(0.03f);
            duck.TickDucking(0.03f);

            Assert.That(audioCtrl.ArmorImpactsPlayedCount, Is.EqualTo(0));
            Assert.That(audioCtrl.FleshImpactsPlayedCount, Is.EqualTo(0));
            Assert.That(audioCtrl.VocalEffortsPlayedCount, Is.EqualTo(0));
            Assert.That(audioCtrl.HeartbeatVolume, Is.EqualTo(0f));
            Assert.That(filter.cutoffFrequency, Is.EqualTo(AudioDuckingState.NormalCutoffHz).Within(1f));
        }

        [UnityTest]
        public IEnumerator DamageAudioAndDucking_SteadyStateUpdate_AllocatesZeroBytesPerFrame()
        {
            (CoopPlayerDamageFeedbackBridge bridge, CoopDamageAudioController audioCtrl, CoopAudioDuckingDriver duck, _) =
                CreateAudioTestRig();
            yield return null;

            // Warmup JIT, procedural clips, and cached AudioSources
            audioCtrl.SetHealthRatio(0.25f);
            duck.SetHealthRatio(0.25f);
            bridge.ReportAuthoritativeDamage(new Vector3(0f, 0f, -3f), 30f, 10f, 20f, 0.25f, false);
            audioCtrl.TickAudio(1f / 60f);
            duck.TickDucking(1f / 60f);
            audioCtrl.ResetAudioState();
            duck.ResetDucking();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 15)
                    bridge.ReportAuthoritativeDamage(new Vector3(-3f, 0f, 0f), 30f, 0f, 30f, 0.20f, false);
                if (f == 45)
                {
                    audioCtrl.SetHealthRatio(0.80f);
                    duck.SetHealthRatio(0.80f);
                }

                audioCtrl.TickAudio(1f / 60f);
                duck.TickDucking(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopDamageAudioController and CoopAudioDuckingDriver steady-state ticks must allocate 0 B/frame.");
        }

        [UnityTest]
        public IEnumerator ZombieAgent_TelegraphWhiffAndCancelOnDeath_BehaveDeterministically()
        {
            var go = new GameObject("SFeel03_ZombieAgentTest");
            _spawned.Add(go);
            var agent = go.AddComponent<CoopZombieAgent>();
            ZombieArchetypeSpec stalkerSpec = BalanceCatalog.CreateDefaultV2().GetZombieSpec(ZombieArchetype.Stalker);
            agent.Initialize(1, ZombieArchetype.Stalker, 120f, stalkerSpec, null, null, null, null);
            yield return null;

            // 1. Trigger telegraph at 1.80m
            ZombieMeleeStepResult start = agent.StepMeleeWindupForTesting(1.80f, targetAlive: true, dt: 0.016f);
            Assert.That(start.StartedTelegraph, Is.True);
            Assert.That(agent.TelegraphSnarlCount, Is.EqualTo(1));
            Assert.That(agent.MeleeWindupPhase, Is.EqualTo(ZombieMeleePhase.Windup));

            // 2. Player dodges out to 3.0m before Stalker windup (0.26s) completes -> clean Whiff
            for (int i = 0; i < 6; i++)
                agent.StepMeleeWindupForTesting(3.00f, targetAlive: true, dt: 0.05f);

            Assert.That(agent.MeleeWhiffCount, Is.EqualTo(1));
            Assert.That(agent.MeleeHitsLandedCount, Is.EqualTo(0));

            // Recover back to Idle
            for (int i = 0; i < 10; i++)
                agent.StepMeleeWindupForTesting(3.00f, targetAlive: true, dt: 0.05f);
            Assert.That(agent.MeleeWindupPhase, Is.EqualTo(ZombieMeleePhase.Idle));

            // 3. Start second windup, then kill zombie -> cancels immediately with zero ghost hits
            ZombieMeleeStepResult secondStart = agent.StepMeleeWindupForTesting(1.70f, targetAlive: true, dt: 0.016f);
            Assert.That(secondStart.StartedTelegraph, Is.True);
            agent.ApplyDamage(9999, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, null);
            Assert.That(agent.IsDead, Is.True);
            Assert.That(agent.MeleeWindupPhase, Is.EqualTo(ZombieMeleePhase.Idle));
            Assert.That(agent.MeleeHitsLandedCount, Is.EqualTo(0));
        }

        private (
            CoopPlayerDamageFeedbackBridge bridge,
            CoopDamageAudioController audioCtrl,
            CoopAudioDuckingDriver duck,
            AudioLowPassFilter filter) CreateAudioTestRig()
        {
            var root = new GameObject("SFeel03AudioRig");
            _spawned.Add(root);

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            var filter = camGo.AddComponent<AudioLowPassFilter>();

            var bridge = root.AddComponent<CoopPlayerDamageFeedbackBridge>();
            var audioCtrl = root.AddComponent<CoopDamageAudioController>();
            var duck = root.AddComponent<CoopAudioDuckingDriver>();

            audioCtrl.Configure(bridge, null);
            duck.Configure(bridge, null, cam, filter);

            return (bridge, audioCtrl, duck, filter);
        }
    }
}
