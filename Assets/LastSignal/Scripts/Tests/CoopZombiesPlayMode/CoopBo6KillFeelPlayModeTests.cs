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
    public sealed class CoopBo6KillFeelPlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<ScriptableObject> _spawnedAssets = new List<ScriptableObject>();

        [SetUp]
        public void SetUp()
        {
            CoopGoreSettings.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            CoopGoreSettings.ResetForTests();
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();

            for (int i = 0; i < _spawnedAssets.Count; i++)
            {
                if (_spawnedAssets[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawnedAssets[i]);
            }
            _spawnedAssets.Clear();
        }

        [UnityTest]
        public IEnumerator CriticalKill_TriggersDoubleXHitmarker_Pop_FovPulse_MicroHitstop_TieredGibs_Torque_AndZeroGcPerFrame()
        {
            KillFeelBundle b = CreateBundle();
            yield return null;

            // Warm-up run so pools, audio clips, and TMP glyph meshes are pre-warmed
            b.Orchestrator.ExecuteExplosiveKill(
                KillFeedbackType.CriticalHeadKill,
                LimbZone.Head,
                b.ZombieRoot.transform.position + Vector3.up * 1.5f,
                b.ZombieRoot.transform.position,
                Vector3.forward,
                "wpn_m870_pump",
                isLocalKiller: true,
                ragdollController: b.Ragdoll,
                localViewModel: b.VmAnim,
                fallbackCamera: b.Cam,
                hitmarkerHud: b.HitmarkerHud,
                scorePoints: 115);

            for (int i = 0; i < 12; i++)
            {
                b.Orchestrator.StepOrchestrator(0.02f);
                b.Audio.StepAudio(0.02f);
                b.HitmarkerHud.StepForTesting(0.02f);
                b.GibPool.StepPool(0.02f);
                b.SprayPool.StepPool(0.02f);
                b.DecalPool.StepPools(0.02f);
                b.VmAnim.TickProceduralMotion(0.02f);
                b.Ragdoll.StepRagdollPhysics(0.02f);
            }

            b.Orchestrator.ResetComboForTesting();
            b.Orchestrator.ClearAll();
            b.Audio.ResetStatsForTesting();
            b.HitmarkerHud.ClearAll();
            b.GibPool.ClearAll();
            b.SprayPool.ReleaseAll();
            b.DecalPool.ClearAll();
            b.Ragdoll.ResetForPool();
            b.VmAnim.ClearMicroHitstop();
            b.Cam.fieldOfView = 90f;

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            bool sawFovPunch = false;
            bool sawDoubleX = false;
            bool sawHitstop = false;

            for (int f = 0; f < 60; f++)
            {
                if (f == 5)
                {
                    b.Orchestrator.ExecuteExplosiveKill(
                        KillFeedbackType.CriticalHeadKill,
                        LimbZone.Head,
                        b.ZombieRoot.transform.position + Vector3.up * 1.5f,
                        b.ZombieRoot.transform.position,
                        Vector3.forward,
                        "wpn_m870_pump",
                        isLocalKiller: true,
                        ragdollController: b.Ragdoll,
                        localViewModel: b.VmAnim,
                        fallbackCamera: b.Cam,
                        hitmarkerHud: b.HitmarkerHud,
                        scorePoints: 115);

                    sawDoubleX = b.HitmarkerHud.IsVisible && b.HitmarkerHud.IsDoubleXActive;
                    sawHitstop = b.VmAnim.IsMicroHitstopActive;
                }

                b.Orchestrator.StepOrchestrator(0.02f);
                b.Audio.StepAudio(0.02f);
                b.HitmarkerHud.StepForTesting(0.02f);
                b.GibPool.StepPool(0.02f);
                b.SprayPool.StepPool(0.02f);
                b.DecalPool.StepPools(0.02f);
                b.VmAnim.TickProceduralMotion(0.02f);
                b.Ragdoll.StepRagdollPhysics(0.02f);

                if (b.Cam.fieldOfView < 89.9f)
                    sawFovPunch = true;
            }

            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L), "Steady-state BO6 kill feel must allocate 0 B/frame GC.");
            Assert.That(Time.timeScale, Is.EqualTo(1.0f), "Time.timeScale must never be mutated.");
            Assert.That(sawDoubleX, Is.True);
            Assert.That(sawHitstop, Is.True);
            Assert.That(sawFovPunch, Is.True);
            Assert.That(b.Cam.fieldOfView, Is.EqualTo(90.0f).Within(0.001f), "FOV must return cleanly to base FOV.");
            Assert.That(b.GibPool.LastBurstFastCount, Is.EqualTo(3));
            Assert.That(b.GibPool.LastBurstMediumCount, Is.EqualTo(5));
            Assert.That(b.GibPool.LastBurstHeavyCount, Is.EqualTo(2));
            Assert.That(b.Audio.TotalReliefChimesPlayed, Is.EqualTo(1));
            Assert.That(b.Audio.LastReliefChimeWasLocal2D, Is.True);
            Assert.That(b.HitmarkerHud.TotalPopsTriggered, Is.GreaterThanOrEqualTo(1));
            Assert.That(b.Ragdoll.LastAppliedSpinTorque.x, Is.LessThan(0f));
        }

        [UnityTest]
        public IEnumerator ReducedGore_SuppressesGibsAndDecals_WhilePreservingReliefChime_Hitmarker_AndCriticalPop()
        {
            KillFeelBundle b = CreateBundle();
            CoopGoreSettings.SetReducedGore(true, persist: false);
            yield return null;

            int popsBefore = b.HitmarkerHud.TotalPopsTriggered;
            b.Orchestrator.ExecuteExplosiveKill(
                KillFeedbackType.CriticalHeadKill,
                LimbZone.Head,
                b.ZombieRoot.transform.position + Vector3.up * 1.5f,
                b.ZombieRoot.transform.position,
                Vector3.forward,
                "wpn_m9_9mm",
                isLocalKiller: true,
                ragdollController: b.Ragdoll,
                localViewModel: b.VmAnim,
                fallbackCamera: b.Cam,
                hitmarkerHud: b.HitmarkerHud,
                scorePoints: 115);

            for (int i = 0; i < 15; i++)
            {
                b.Orchestrator.StepOrchestrator(0.02f);
                b.Audio.StepAudio(0.02f);
                b.HitmarkerHud.StepForTesting(0.02f);
            }

            Assert.That(b.GibPool.ActiveGibCount, Is.EqualTo(0));
            Assert.That(b.DecalPool.ActiveDecalCount, Is.EqualTo(0));
            Assert.That(b.SprayPool.ActiveFountainCount, Is.EqualTo(0));
            Assert.That(b.Orchestrator.TotalHydrostaticMistsSpawned, Is.EqualTo(0));
            Assert.That(b.Audio.TotalReliefChimesPlayed, Is.EqualTo(1));
            Assert.That(b.HitmarkerHud.TotalPopsTriggered, Is.EqualTo(popsBefore + 1));
            Assert.That(b.HitmarkerHud.IsDoubleXActive, Is.True);
        }

        [UnityTest]
        public IEnumerator RemoteExplosiveGoreReplay_ReplicatesGibsAndTorque_WithZeroKillerChimeHitmarkerFovOrHitstop()
        {
            KillFeelBundle b = CreateBundle();
            yield return null;

            Bo6ExplosiveGoreNetPayload payload = Bo6ExplosiveGoreNetPayload.Pack(
                KillFeedbackType.CriticalHeadKill,
                LimbZone.Head,
                8.8f,
                new Float3(0f, 0f, 1f));

            b.NetSync.ApplyRemoteExplosiveGore(in payload);
            for (int i = 0; i < 15; i++)
            {
                b.Orchestrator.StepOrchestrator(0.02f);
                b.Audio.StepAudio(0.02f);
                b.HitmarkerHud.StepForTesting(0.02f);
            }

            Assert.That(b.NetSync.TotalExplosiveGorePayloadsApplied, Is.EqualTo(1));
            Assert.That(b.GibPool.ActiveGibCount, Is.EqualTo(10));
            Assert.That(b.Ragdoll.IsRagdollActive, Is.True);
            Assert.That(b.Audio.TotalReliefChimesPlayed, Is.EqualTo(0));
            Assert.That(b.HitmarkerHud.TotalKillsDisplayed, Is.EqualTo(0));
            Assert.That(b.Orchestrator.TotalLocalFovPulsesTriggered, Is.EqualTo(0));
            Assert.That(b.Orchestrator.TotalLocalMicroHitstopsTriggered, Is.EqualTo(0));
            Assert.That(b.Cam.fieldOfView, Is.EqualTo(90f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator ReducedCameraShake_ScalesFovPulseToQuarter_AndOnDisableRestoresBaseFov()
        {
            KillFeelBundle b = CreateBundle();
            b.Orchestrator.SetReducedCameraShake(true);
            yield return null;

            b.Orchestrator.ExecuteExplosiveKill(
                KillFeedbackType.CriticalHeadKill,
                LimbZone.Head,
                b.ZombieRoot.transform.position + Vector3.up * 1.5f,
                b.ZombieRoot.transform.position,
                Vector3.forward,
                "wpn_m9_9mm",
                isLocalKiller: true,
                fallbackCamera: b.Cam,
                hitmarkerHud: b.HitmarkerHud);

            b.Orchestrator.StepOrchestrator(0.025f);
            Assert.That(b.Cam.fieldOfView, Is.EqualTo(90f - (0.85f * 0.25f)).Within(0.02f));

            // Disabling orchestrator mid-pulse must restore base FOV immediately
            b.Orchestrator.enabled = false;
            Assert.That(b.Cam.fieldOfView, Is.EqualTo(90f).Within(0.001f));
        }

        private struct KillFeelBundle
        {
            public CoopExplosiveGoreOrchestrator Orchestrator;
            public CoopBo6KillAudioController Audio;
            public CoopBo6HitmarkerHud HitmarkerHud;
            public CoopBallisticGibPool GibPool;
            public CoopArterialSprayPool SprayPool;
            public CoopExpandingBloodDecalPool DecalPool;
            public CoopRegionalRagdollController Ragdoll;
            public CoopDismembermentNetSync NetSync;
            public CoopProceduralViewModelAnimator VmAnim;
            public GameObject ZombieRoot;
            public Camera Cam;
        }

        private KillFeelBundle CreateBundle()
        {
            var orchGo = new GameObject("TestBo6Orchestrator");
            _spawned.Add(orchGo);
            var orch = orchGo.AddComponent<CoopExplosiveGoreOrchestrator>();
            orch.EnsureInitialized();

            var audioGo = new GameObject("TestBo6Audio");
            _spawned.Add(audioGo);
            var audio = audioGo.AddComponent<CoopBo6KillAudioController>();
            audio.EnsureInitialized();

            var gibGo = new GameObject("TestBo6GibPool");
            _spawned.Add(gibGo);
            var gibPool = gibGo.AddComponent<CoopBallisticGibPool>();
            gibPool.EnsurePrewarmed();

            var sprayGo = new GameObject("TestBo6SprayPool");
            _spawned.Add(sprayGo);
            var sprayPool = sprayGo.AddComponent<CoopArterialSprayPool>();
            sprayPool.EnsurePrewarmed();

            var decalGo = new GameObject("TestBo6DecalPool");
            _spawned.Add(decalGo);
            var decalPool = decalGo.AddComponent<CoopExpandingBloodDecalPool>();
            decalPool.EnsurePrewarmed();

            var canvasGo = new GameObject("TestBo6Canvas", typeof(Canvas));
            _spawned.Add(canvasGo);
            var hud = canvasGo.AddComponent<CoopBo6HitmarkerHud>();
            hud.Configure(canvasGo.GetComponent<RectTransform>(), null);

            var camGo = new GameObject("TestBo6Cam");
            _spawned.Add(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 90f;

            var vmGo = new GameObject("TestBo6Vm");
            _spawned.Add(vmGo);
            var pivotGo = new GameObject("TestWeaponPivot");
            pivotGo.transform.SetParent(vmGo.transform, false);
            var vmAnim = vmGo.AddComponent<CoopProceduralViewModelAnimator>();
            var profile = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            _spawnedAssets.Add(profile);
            vmAnim.ConfigureBindings(pivotGo.transform, camGo.transform, null);
            vmAnim.SetProfile(profile, null);

            var zombieGo = new GameObject("TestBo6Zombie");
            _spawned.Add(zombieGo);

            var chestGo = new GameObject("B-chest");
            chestGo.transform.SetParent(zombieGo.transform, false);
            chestGo.transform.localPosition = new Vector3(0f, 1.15f, 0f);
            var chestRb = chestGo.AddComponent<Rigidbody>();
            chestGo.AddComponent<CapsuleCollider>();

            var headGo = new GameObject("B-head");
            headGo.transform.SetParent(chestGo.transform, false);
            headGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            var headRb = headGo.AddComponent<Rigidbody>();
            headGo.AddComponent<CapsuleCollider>();

            var ragdoll = zombieGo.AddComponent<CoopRegionalRagdollController>();
            ragdoll.BindRagdollRigForTesting(null, null, new[] { chestRb, headRb });
            ragdoll.BindZoneRigidbody(LimbZone.Torso, chestRb);
            ragdoll.BindZoneRigidbody(LimbZone.Head, headRb);

            var netSync = zombieGo.AddComponent<CoopDismembermentNetSync>();
            netSync.BindForTesting(null, null, ragdoll);

            return new KillFeelBundle
            {
                Orchestrator = orch,
                Audio = audio,
                HitmarkerHud = hud,
                GibPool = gibPool,
                SprayPool = sprayPool,
                DecalPool = decalPool,
                Ragdoll = ragdoll,
                NetSync = netSync,
                VmAnim = vmAnim,
                ZombieRoot = zombieGo,
                Cam = cam
            };
        }
    }
}
