using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopHitReactionPlayModeTests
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
        public IEnumerator HitReactionController_HeadshotRotatesBonesInLateUpdate_ClampsWithin35Deg_AndSettlesOnReset()
        {
            (CoopZombieHitReactionController ctrl, Transform spine, Transform head, _) = CreateZombieReactionRig();
            yield return null;

            Quaternion initialHeadRot = head.localRotation;

            // Multi-pellet burst exceeds raw 35 deg sum if unclamped -> must stay clamped to +-35 deg
            for (int p = 0; p < 8; p++)
                ctrl.ApplyBulletHit(ZombieHitZone.Head, ZombieHitReactionState.M870PelletStaggerPower, Vector3.forward);

            Assert.That(Mathf.Abs(ctrl.CurrentHeadFlinchDeg.X), Is.LessThanOrEqualTo(35.0f));
            Assert.That(Mathf.Abs(ctrl.CurrentSpineFlinchDeg.X), Is.LessThanOrEqualTo(35.0f));

            // Apply single frame of LateUpdate / TickAndApplyBoneFlinch -> head & spine bones rotate measurably
            ctrl.StepForTesting(1f / 60f);
            Assert.That(Quaternion.Angle(initialHeadRot, head.localRotation), Is.GreaterThan(1.0f));

            // Settle spring to rest over 0.45s
            for (int f = 0; f < 30; f++)
            {
                spine.localRotation = Quaternion.identity;
                head.localRotation = Quaternion.identity;
                ctrl.StepForTesting(0.016f);
            }

            Assert.That(ctrl.IsFlinchActive, Is.False);
            Assert.That(ctrl.CurrentHeadFlinchDeg.Magnitude, Is.LessThan(0.05f));

            // Pool recycle ResetReaction() clears stagger + speed mult + bone springs
            ctrl.ResetReaction();
            Assert.That(ctrl.IsStaggered, Is.False);
            Assert.That(ctrl.StaggerAccumulated, Is.EqualTo(0f));
            Assert.That(ctrl.StaggerCooldownRemainingSec, Is.EqualTo(0f));
            Assert.That(ctrl.CurrentMoveSpeedMultiplier, Is.EqualTo(1.0f));
        }

        [UnityTest]
        public IEnumerator HitReactionController_StaggerInterruptsActiveMeleeWindup_AndSlowsMovement()
        {
            var zombieGo = new GameObject("SFeel05ZombieAgent");
            _spawned.Add(zombieGo);
            var spine = new GameObject("UpperChest").transform;
            spine.SetParent(zombieGo.transform, false);
            var head = new GameObject("Head").transform;
            head.SetParent(spine, false);

            var agent = zombieGo.AddComponent<CoopZombieAgent>();
            agent.InitializeSpawn(77, ZombieArchetype.Shambler, 250f, 3.0f, Vector3.zero);
            yield return null;

            // Start melee windup
            ZombieMeleeStepResult startWindup = agent.StepMeleeWindupForTesting(1.2f, targetAlive: true, dt: 0.05f);
            Assert.That(startWindup.StartedTelegraph, Is.True);
            Assert.That(agent.MeleeWindupPhase, Is.EqualTo(ZombieMeleePhase.Windup));

            float baseMoveSpeed = agent.EffectiveMoveSpeedMeters;

            // Blast zombie torso with heavy stagger hits until stagger triggers
            CoopZombieHitReactionController controller = agent.LocationalHitReactionController;
            Assert.That(controller, Is.Not.Null);
            controller.BindBonesForTesting(spine, head, null, agent);

            controller.ApplyBulletHit(ZombieHitZone.Torso, 30f, Vector3.forward);
            HitReactionImpulseResult interruptHit = controller.ApplyBulletHit(ZombieHitZone.Torso, 30f, Vector3.forward);

            Assert.That(interruptHit.TriggeredStaggerInterrupt, Is.True);
            Assert.That(controller.IsStaggered, Is.True);
            Assert.That(agent.MeleeWindupPhase, Is.EqualTo(ZombieMeleePhase.Idle),
                "Heavy stagger mid-windup must cancel ZombieMeleeWindupState cleanly.");
            Assert.That(agent.EffectiveMoveSpeedMeters, Is.LessThan(baseMoveSpeed * 0.5f));
        }

        [UnityTest]
        public IEnumerator FatalHeadshot_ExtinguishesEyeGlowImmediately_AndTriggersCrimsonHitmarkerAndAudio()
        {
            (CoopZombieHitReactionController ctrl, _, _, CoopZombieEyeGlowController eyeGlow) = CreateZombieReactionRig();
            var canvasGo = new GameObject("SFeel05HudCanvas", typeof(RectTransform), typeof(Canvas));
            _spawned.Add(canvasGo);
            var hud = canvasGo.AddComponent<CoopHitmarkerHud>();
            var audio = canvasGo.AddComponent<CoopHitConfirmationAudio>();
            hud.Configure(canvasGo.GetComponent<RectTransform>(), null, null);
            audio.EnsureInitialized();
            yield return null;

            Assert.That(eyeGlow.IsAliveGlowActive, Is.True);
            Assert.That(eyeGlow.CurrentGlowFactor01, Is.GreaterThan(0.9f));

            ctrl.ApplyBulletHit(ZombieHitZone.Head, ZombieHitReactionState.M9StaggerPower, Vector3.forward, isFatal: true);
            Assert.That(eyeGlow.IsAliveGlowActive, Is.False);
            Assert.That(eyeGlow.CurrentGlowFactor01, Is.EqualTo(0f));

            // White body hit (1.0x, 0.11s)
            hud.TriggerHit(isHeadshot: false, isFatal: false);
            Assert.That(hud.IsVisible, Is.True);
            Assert.That(hud.IsCriticalHit, Is.False);
            Assert.That(hud.CurrentScale, Is.EqualTo(1.0f).Within(0.01f));
            Assert.That(hud.ActiveColor, Is.EqualTo(CoopHitmarkerHud.BodyWhiteColor));

            // Crimson headshot kill (1.35x -> 1.0x, 0.15s)
            hud.TriggerHit(isHeadshot: true, isFatal: true);
            Assert.That(hud.IsVisible, Is.True);
            Assert.That(hud.IsCriticalHit, Is.True);
            Assert.That(hud.CurrentScale, Is.EqualTo(1.35f).Within(0.01f));
            Assert.That(hud.ActiveColor, Is.EqualTo(CoopHitmarkerHud.CriticalCrimsonColor));

            audio.PlayHitConfirmation(isHeadshot: true, isFatal: true);
            Assert.That(audio.HeadshotCrunchCount, Is.EqualTo(1));
            Assert.That(audio.FatalKillTickCount, Is.EqualTo(1));
            Assert.That(audio.LastPitchPlayed, Is.InRange(CoopHitConfirmationAudio.HeadshotPitchMin, CoopHitConfirmationAudio.HeadshotPitchMax));
        }

        [UnityTest]
        public IEnumerator SteadyState_HitReactionHudAndAudio_AllocatesZeroBytesPerFrame()
        {
            (CoopZombieHitReactionController ctrl, Transform spine, Transform head, _) = CreateZombieReactionRig();
            var hudGo = new GameObject("SFeel05PerfHud", typeof(RectTransform), typeof(Canvas));
            _spawned.Add(hudGo);
            var hud = hudGo.AddComponent<CoopHitmarkerHud>();
            var audio = hudGo.AddComponent<CoopHitConfirmationAudio>();
            hud.Configure(hudGo.GetComponent<RectTransform>(), null, null);
            audio.EnsureInitialized();
            yield return null;

            // Warmup JIT & caches
            ctrl.ApplyBulletHit(ZombieHitZone.Head, 25f, Vector3.forward);
            hud.TriggerHit(isHeadshot: true, isFatal: true);
            audio.PlayHitConfirmation(isHeadshot: true, isFatal: true);
            ctrl.StepForTesting(1f / 60f);
            hud.StepForTesting(1f / 60f);
            ctrl.ResetReaction();
            hud.Clear();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 15)
                {
                    ctrl.ApplyBulletHit(ZombieHitZone.Torso, 22f, Vector3.forward);
                    hud.TriggerHit(isHeadshot: false, isFatal: false);
                    audio.PlayHitConfirmation(isHeadshot: false, isFatal: false);
                }

                spine.localRotation = Quaternion.identity;
                head.localRotation = Quaternion.identity;
                ctrl.StepForTesting(1f / 60f);
                hud.StepForTesting(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopZombieHitReactionController, CoopHitmarkerHud, and CoopHitConfirmationAudio must allocate 0 B/frame steady-state GC.");
        }

        private (
            CoopZombieHitReactionController ctrl,
            Transform spine,
            Transform head,
            CoopZombieEyeGlowController eyeGlow) CreateZombieReactionRig()
        {
            var root = new GameObject("SFeel05ZombieRig");
            _spawned.Add(root);

            var spine = new GameObject("UpperChest").transform;
            spine.SetParent(root.transform, false);
            var head = new GameObject("Head").transform;
            head.SetParent(spine, false);

            var eyeGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eyeGo.name = "LeftEyeGlow";
            eyeGo.transform.SetParent(head, false);
            var eyeRenderer = eyeGo.GetComponent<Renderer>();

            var eyeGlow = root.AddComponent<CoopZombieEyeGlowController>();
            eyeGlow.BindEyeRenderers(new[] { eyeRenderer });
            eyeGlow.ConfigureForArchetype(ZombieArchetype.Shambler);

            var ctrl = root.AddComponent<CoopZombieHitReactionController>();
            ctrl.BindBonesForTesting(spine, head, eyeGlow, null);

            return (ctrl, spine, head, eyeGlow);
        }
    }
}
