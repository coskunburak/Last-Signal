using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using MessagePipe;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using VContainer;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class S035E_Audio_And_Routing_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            CoopAcousticOcclusionEmitter.ResetRegistryForTests();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }

            _spawned.Clear();
            CoopAcousticOcclusionEmitter.ResetRegistryForTests();
        }

        [UnityTest]
        public IEnumerator AcousticOcclusionEmitter_AttenuatesThroughOneAndTwoWalls_AndRecoversWhenClear()
        {
            yield return null;

            Vector3 listenerPos = Vector3.zero;
            CoopAcousticOcclusionEmitter emitter = CreateEmitter("S035E_Emitter", new Vector3(0f, 0f, 12f), initialTimer: 0f);

            GameObject wall1 = CreateWall("S035E_Wall1", new Vector3(0f, 0f, 5f), new Vector3(6f, 4f, 0.5f));
            Physics.SyncTransforms();

            CoopAcousticOcclusionEmitter.RecomputeActiveVoicePriorities(listenerPos);
            emitter.StepOcclusion(0.11f, listenerPos);

            Assert.AreEqual(1, emitter.LastWallHitCount);
            Assert.IsTrue(emitter.TargetOcclusionResult.ShouldSampleRay);
            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.SingleWallCutoffHz, emitter.TargetOcclusionResult.LowPassCutoffHz, 1e-3f);
            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.SingleWallVolumeScale01, emitter.TargetOcclusionResult.VolumeScale01, 1e-4f);

            for (int i = 0; i < 30; i++)
                emitter.StepOcclusion(0.05f, listenerPos);

            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.SingleWallCutoffHz, emitter.CurrentCutoffHz, 25f);
            if (!emitter.IsUsingSteamAudio)
            {
                AudioLowPassFilter lpf = emitter.GetComponent<AudioLowPassFilter>();
                Assert.IsNotNull(lpf);
                Assert.AreEqual(AcousticOcclusionAndRoutingDomain.SingleWallCutoffHz, lpf.cutoffFrequency, 25f);
            }

            GameObject wall2 = CreateWall("S035E_Wall2", new Vector3(0f, 0f, 8f), new Vector3(6f, 4f, 0.5f));
            Physics.SyncTransforms();

            emitter.StepOcclusion(0.11f, listenerPos);
            Assert.AreEqual(2, emitter.LastWallHitCount);
            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.OccludedCutoffHz, emitter.TargetOcclusionResult.LowPassCutoffHz, 1e-3f);
            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.OccludedVolumeScale01, emitter.TargetOcclusionResult.VolumeScale01, 1e-4f);

            wall1.SetActive(false);
            wall2.SetActive(false);
            Physics.SyncTransforms();

            emitter.StepOcclusion(0.11f, listenerPos);
            Assert.AreEqual(0, emitter.LastWallHitCount);
            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.ClearCutoffHz, emitter.TargetOcclusionResult.LowPassCutoffHz, 1e-3f);
            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.ClearVolumeScale01, emitter.TargetOcclusionResult.VolumeScale01, 1e-4f);
        }

        [UnityTest]
        public IEnumerator AcousticOcclusionEmitter_Enforces12VoiceCap_And32mCulling()
        {
            yield return null;

            Vector3 listenerPos = Vector3.zero;
            var emitters = new CoopAcousticOcclusionEmitter[16];
            for (int i = 0; i < 15; i++)
            {
                float distance = 2f + i * 2f;
                emitters[i] = CreateEmitter($"S035E_Voice_{i}", new Vector3(0f, 0f, distance), initialTimer: 0f);
            }

            emitters[15] = CreateEmitter("S035E_Voice_Culled40m", new Vector3(0f, 0f, 40f), initialTimer: 0f);

            CoopAcousticOcclusionEmitter.RecomputeActiveVoicePriorities(listenerPos);
            for (int i = 0; i < emitters.Length; i++)
                emitters[i].StepOcclusion(0.11f, listenerPos);

            Assert.AreEqual(16, CoopAcousticOcclusionEmitter.ActiveEmitterCount);
            Assert.AreEqual(
                AcousticOcclusionAndRoutingDomain.MaxSimultaneousOccludedVoices,
                CoopAcousticOcclusionEmitter.ActiveOccludedVoiceCount);

            for (int i = 0; i < 12; i++)
            {
                Assert.AreEqual(i, emitters[i].AssignedVoiceIndex);
                Assert.IsTrue(emitters[i].TargetOcclusionResult.ShouldSampleRay);
                Assert.AreEqual(1, emitters[i].RaycastSampleCount);
            }

            for (int i = 12; i < emitters.Length; i++)
            {
                Assert.AreEqual(i, emitters[i].AssignedVoiceIndex);
                Assert.IsFalse(emitters[i].TargetOcclusionResult.ShouldSampleRay);
                Assert.AreEqual(0, emitters[i].RaycastSampleCount);
            }
        }

        [UnityTest]
        public IEnumerator AcousticOcclusionEmitter_SteadyStateSteps_AllocateZeroBytes()
        {
            yield return null;

            Vector3 listenerPos = Vector3.zero;
            CreateWall("S035E_ZeroGcWall", new Vector3(0f, 0f, 5f), new Vector3(20f, 4f, 0.5f));
            Physics.SyncTransforms();

            var emitters = new CoopAcousticOcclusionEmitter[AcousticOcclusionAndRoutingDomain.MaxSimultaneousOccludedVoices];
            for (int i = 0; i < emitters.Length; i++)
                emitters[i] = CreateEmitter($"S035E_ZeroGc_{i}", new Vector3(i * 0.5f, 0f, 10f + i * 0.25f), initialTimer: 0f);

            CoopAcousticOcclusionEmitter.RecomputeActiveVoicePriorities(listenerPos);

            for (int w = 0; w < 20; w++)
            {
                for (int i = 0; i < emitters.Length; i++)
                    emitters[i].StepOcclusion(0.05f, listenerPos);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 60; frame++)
            {
                CoopAcousticOcclusionEmitter.RecomputeActiveVoicePriorities(listenerPos);
                for (int i = 0; i < emitters.Length; i++)
                    emitters[i].StepOcclusion(0.016f, listenerPos);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;

            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B steady-state GC for 12 emitters across 60 frames, got {allocated} B.");
        }

        [UnityTest]
        public IEnumerator MatchLifetimeScope_DispatchesGameplayEvents_WithZeroGcAllocation()
        {
            yield return null;

            GameObject scopeGo = new GameObject("S035E_LifetimeScope");
            scopeGo.SetActive(false);
            _spawned.Add(scopeGo);

            CoopMatchLifetimeScope scope = scopeGo.AddComponent<CoopMatchLifetimeScope>();
            scopeGo.SetActive(true);

            Assert.IsNotNull(scope.Container);

            var zombiePub = scope.Container.Resolve<IPublisher<ZombieKilledEvent>>();
            var zombieSub = scope.Container.Resolve<ISubscriber<ZombieKilledEvent>>();
            var wavePub = scope.Container.Resolve<IPublisher<WaveChangedEvent>>();
            var waveSub = scope.Container.Resolve<ISubscriber<WaveChangedEvent>>();
            var perkPub = scope.Container.Resolve<IPublisher<PerkAcquiredEvent>>();
            var perkSub = scope.Container.Resolve<ISubscriber<PerkAcquiredEvent>>();
            var faultPub = scope.Container.Resolve<IPublisher<FlashlightFaultEvent>>();
            var faultSub = scope.Container.Resolve<ISubscriber<FlashlightFaultEvent>>();

            var zombieHandler = new RecordingHandler<ZombieKilledEvent>();
            var waveHandler = new RecordingHandler<WaveChangedEvent>();
            var perkHandler = new RecordingHandler<PerkAcquiredEvent>();
            var faultHandler = new RecordingHandler<FlashlightFaultEvent>();

            IDisposable sub1 = zombieSub.Subscribe(zombieHandler);
            IDisposable sub2 = waveSub.Subscribe(waveHandler);
            IDisposable sub3 = perkSub.Subscribe(perkHandler);
            IDisposable sub4 = faultSub.Subscribe(faultHandler);

            var zombieEvt = new ZombieKilledEvent(42, 1, ZombieArchetype.Stalker, true, 130, new Vector3(1f, 0f, 2f));
            var waveEvt = new WaveChangedEvent(4, 5, true, ArenaMapId.BlackwaterClinic);
            var perkEvt = new PerkAcquiredEvent(1, 2, 3);
            var faultEvt = new FlashlightFaultEvent(1, FlashlightFaultKind.BossRoarSurge, 0.75f);

            // Warm up all four brokers before measuring steady-state GC.
            zombiePub.Publish(zombieEvt);
            wavePub.Publish(waveEvt);
            perkPub.Publish(perkEvt);
            faultPub.Publish(faultEvt);

            Assert.AreEqual(1, zombieHandler.Count);
            Assert.AreEqual(42, zombieHandler.LastMessage.ZombieId);
            Assert.AreEqual(ZombieArchetype.Stalker, zombieHandler.LastMessage.Archetype);
            Assert.AreEqual(1, waveHandler.Count);
            Assert.AreEqual(5, waveHandler.LastMessage.CurrentWave);
            Assert.AreEqual(ArenaMapId.BlackwaterClinic, waveHandler.LastMessage.MapId);
            Assert.AreEqual(1, perkHandler.Count);
            Assert.AreEqual(3, perkHandler.LastMessage.TotalPerksOwned);
            Assert.AreEqual(1, faultHandler.Count);
            Assert.AreEqual(FlashlightFaultKind.BossRoarSurge, faultHandler.LastMessage.FaultKind);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                zombiePub.Publish(zombieEvt);
                wavePub.Publish(waveEvt);
                perkPub.Publish(perkEvt);
                faultPub.Publish(faultEvt);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;

            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B GC across 400 MessagePipe dispatches, got {allocated} B.");
            Assert.AreEqual(101, zombieHandler.Count);
            Assert.AreEqual(101, waveHandler.Count);
            Assert.AreEqual(101, perkHandler.Count);
            Assert.AreEqual(101, faultHandler.Count);

            sub1.Dispose();
            sub2.Dispose();
            sub3.Dispose();
            sub4.Dispose();

            zombiePub.Publish(zombieEvt);
            Assert.AreEqual(101, zombieHandler.Count);
        }

        [UnityTest]
        public IEnumerator ArenaMapCatalog_ResolvesDefaultMaps_FogMoods_AndSafeSceneReferences()
        {
            yield return null;

            CoopArenaMapCatalog catalog = ScriptableObject.CreateInstance<CoopArenaMapCatalog>();
            _spawned.Add(catalog);

            Assert.AreEqual(3, catalog.Entries.Count);

            Assert.IsTrue(catalog.TryGetEntry(ArenaMapId.AshCreek, out ArenaMapCatalogEntry ashCreek));
            Assert.IsNotNull(ashCreek.SceneReference);
            Assert.AreEqual(ArenaFogMood.AshCreekIndustrial, catalog.ResolveFogMood(ArenaMapId.AshCreek));

            Assert.IsTrue(catalog.TryGetEntry(ArenaMapId.PineRidgeMill, out ArenaMapCatalogEntry pineRidge));
            Assert.IsNotNull(pineRidge.SceneReference);
            Assert.AreEqual(ArenaFogMood.PineRidgeForest, catalog.ResolveFogMood(ArenaMapId.PineRidgeMill));

            Assert.IsTrue(catalog.TryGetEntry(ArenaMapId.BlackwaterClinic, out ArenaMapCatalogEntry blackwater));
            Assert.IsNotNull(blackwater.SceneReference);
            Assert.AreEqual(ArenaFogMood.BlackwaterClinic, catalog.ResolveFogMood(ArenaMapId.BlackwaterClinic));

            // Unassigned SceneReference entries must return false safely without throwing.
            Assert.IsFalse(catalog.TryResolveScenePath(ArenaMapId.AshCreek, out string path));
            Assert.IsNull(path);
            Assert.IsFalse(catalog.TryResolveSceneName(ArenaMapId.AshCreek, out string sceneName));
            Assert.IsNull(sceneName);
            Assert.IsFalse(catalog.TryResolveSceneGuid(ArenaMapId.AshCreek, out string sceneGuid));
            Assert.IsNull(sceneGuid);

            GameObject scopeGo = new GameObject("S035E_CatalogScope");
            scopeGo.SetActive(false);
            _spawned.Add(scopeGo);

            CoopMatchLifetimeScope scope = scopeGo.AddComponent<CoopMatchLifetimeScope>();
            scope.SetArenaMapCatalog(catalog);
            scopeGo.SetActive(true);

            CoopArenaMapCatalog resolvedCatalog = scope.Container.Resolve<CoopArenaMapCatalog>();
            Assert.AreSame(catalog, resolvedCatalog);
        }

        private CoopAcousticOcclusionEmitter CreateEmitter(string objectName, Vector3 worldPos, float initialTimer)
        {
            GameObject go = new GameObject(objectName);
            go.transform.position = worldPos;
            _spawned.Add(go);

            go.AddComponent<AudioSource>();
            CoopAcousticOcclusionEmitter emitter = go.AddComponent<CoopAcousticOcclusionEmitter>();
            emitter.Configure(~0, baseVolume: 1f, autoUpdate: false, initialSampleTimer: initialTimer);
            return emitter;
        }

        private GameObject CreateWall(string objectName, Vector3 worldPos, Vector3 size)
        {
            GameObject wall = new GameObject(objectName);
            wall.transform.position = worldPos;
            BoxCollider box = wall.AddComponent<BoxCollider>();
            box.size = size;
            _spawned.Add(wall);
            return wall;
        }

        private sealed class RecordingHandler<TMessage> : IMessageHandler<TMessage>
        {
            public int Count { get; private set; }
            public TMessage LastMessage { get; private set; }

            public void Handle(TMessage message)
            {
                Count++;
                LastMessage = message;
            }
        }
    }
}
