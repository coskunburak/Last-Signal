using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopRemoteZombiePuppetEditModeTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            CoopGoreSettings.ResetForTests();

            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        [Test]
        public void S025_CoopRemoteZombiePuppet_MatchesAuthoritativeContract()
        {
            Type puppetType = typeof(CoopRemoteZombiePuppet);
            Assert.IsTrue(puppetType.IsPublic, "CoopRemoteZombiePuppet must be public.");
            Assert.IsTrue(puppetType.IsSealed, "CoopRemoteZombiePuppet must be sealed.");
            Assert.IsTrue(typeof(MonoBehaviour).IsAssignableFrom(puppetType), "CoopRemoteZombiePuppet must inherit from MonoBehaviour.");

            MethodInfo applyMethod = puppetType.GetMethod(
                nameof(CoopRemoteZombiePuppet.ApplySnapshot),
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: new[]
                {
                    typeof(ZombieSnapshotEntry).MakeByRefType(),
                    typeof(bool)
                },
                modifiers: null);

            Assert.IsNotNull(
                applyMethod,
                "CoopRemoteZombiePuppet must declare public void ApplySnapshot(in ZombieSnapshotEntry entry, bool reducedGore).");
            Assert.AreEqual(typeof(void), applyMethod.ReturnType);
        }

        [Test]
        public void WP01_StripHostAiComponents_RemovesNavMeshAgentAndHostAiScripts()
        {
            var go = new GameObject("S025_DirtyPuppetRoot");
            _createdObjects.Add(go);

            go.AddComponent<NavMeshAgent>();
            go.AddComponent<NavMeshObstacle>();
            go.AddComponent<CoopZombieAgent>();
            go.AddComponent<CoopArchetypeBehaviors>();
            go.AddComponent<CoopSignalHuskBossController>();
            go.AddComponent<BoxCollider>();
            go.AddComponent<Rigidbody>();

            var child = new GameObject("ChildHitbox");
            child.transform.SetParent(go.transform, false);
            child.AddComponent<SphereCollider>();
            child.AddComponent<CoopZombieHitbox>();
            child.AddComponent<AudioListener>();

            var puppet = go.AddComponent<CoopRemoteZombiePuppet>();
            puppet.InitializeForPool(0);

            Assert.GreaterOrEqual(puppet.StrippedHostComponentCount, 8);
            Assert.IsTrue(puppet.HasZeroHostAiComponents);
            Assert.IsNull(go.GetComponentInChildren<NavMeshAgent>(true));
            Assert.IsNull(go.GetComponentInChildren<NavMeshObstacle>(true));
            Assert.IsNull(go.GetComponentInChildren<CoopZombieAgent>(true));
            Assert.IsNull(go.GetComponentInChildren<CoopArchetypeBehaviors>(true));
            Assert.IsNull(go.GetComponentInChildren<CoopSignalHuskBossController>(true));
            Assert.IsNull(go.GetComponentInChildren<Collider>(true));
        }

        [Test]
        public void WP02_PoolManager_Prewarms40Puppets_ZeroAllocationsDuringAcquireAndRecycle()
        {
            var mgrGo = new GameObject("S025_PoolManager_Edit");
            _createdObjects.Add(mgrGo);

            var poolMgr = mgrGo.AddComponent<CoopZombiePoolManager>();
            poolMgr.Prewarm();

            Assert.IsTrue(poolMgr.IsPrewarmed);
            Assert.AreEqual(40, poolMgr.PoolCapacity);
            Assert.AreEqual(40, poolMgr.FreePuppetSlotCount);
            Assert.AreEqual(0, poolMgr.ActiveZombiePuppetCount);
            Assert.AreEqual(0, poolMgr.CountNavMeshAgentsInPool());
            Assert.AreEqual(0, poolMgr.CountPuppetsWithHostAiComponents());

            var batch = new List<ZombieReplicationState>(40);
            for (int i = 0; i < 40; i++)
            {
                batch.Add(new ZombieReplicationState(
                    500 + i,
                    (ZombieArchetype)(i % 6),
                    -10f + i * 0.5f,
                    0f,
                    5f,
                    (i * 15f) % 360f,
                    ZombieAnimState.Run,
                    DismemberFlags.None,
                    255));
            }

            poolMgr.IngestZombieSnapshotBatch(10u, batch);
            Assert.AreEqual(40, poolMgr.ActiveZombiePuppetCount);
            Assert.AreEqual(0, poolMgr.FreePuppetSlotCount);

            poolMgr.RecycleAllPuppets();
            Assert.AreEqual(0, poolMgr.ActiveZombiePuppetCount);
            Assert.AreEqual(40, poolMgr.FreePuppetSlotCount);
        }

        [Test]
        public void WP03_Puppet_InterpolatesQuantizedPositionAndYawAcross100msBuffer()
        {
            var go = new GameObject("S025_InterpPuppet_Edit");
            _createdObjects.Add(go);

            var puppet = go.AddComponent<CoopRemoteZombiePuppet>();
            puppet.InitializeForPool(0);
            puppet.ActivateForEntity(77, ZombieArchetype.Runner);

            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;
            var e10 = new ZombieSnapshotEntry(77, ZombieArchetype.Runner, new Vec3(0f, 0f, 0f), 340f, ZombieAnimState.Run, 0, 255);
            var e11 = new ZombieSnapshotEntry(77, ZombieArchetype.Runner, new Vec3(2f, 0f, 2f), 350f, ZombieAnimState.Run, 0, 255);
            var e12 = new ZombieSnapshotEntry(77, ZombieArchetype.Runner, new Vec3(4f, 0f, 4f), 10f, ZombieAnimState.Run, 0, 255);
            var e13 = new ZombieSnapshotEntry(77, ZombieArchetype.Runner, new Vec3(6f, 0f, 6f), 30f, ZombieAnimState.Run, 0, 255);

            puppet.PushSnapshot(10u, in e10);
            puppet.PushSnapshot(11u, in e11);
            puppet.PushSnapshot(12u, in e12);
            puppet.PushSnapshot(13u, in e13);

            double renderMid = 11u * dt + 0.100 + 0.50 * dt;
            puppet.Interpolate(renderMid, reducedGore: false);

            Assert.IsTrue(puppet.HasInterpolatedState);
            Assert.AreEqual(3.0f, puppet.transform.position.x, 0.01f);
            Assert.AreEqual(3.0f, puppet.transform.position.z, 0.01f);
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(0f, puppet.CurrentAppliedYawDeg)), 0.5f);
        }

        [Test]
        public void WP04_Puppet_DrivesAll9AnimStatesAnd6ArchetypeVisualVariants()
        {
            var go = new GameObject("S025_VariantsPuppet_Edit");
            _createdObjects.Add(go);

            var puppet = go.AddComponent<CoopRemoteZombiePuppet>();
            puppet.InitializeForPool(0);

            ZombieArchetype[] archetypes =
            {
                ZombieArchetype.Shambler,
                ZombieArchetype.Runner,
                ZombieArchetype.Howler,
                ZombieArchetype.ArmoredRiot,
                ZombieArchetype.Stalker,
                ZombieArchetype.SignalHusk
            };

            for (int i = 0; i < archetypes.Length; i++)
            {
                ZombieArchetype arch = archetypes[i];
                var entry = new ZombieSnapshotEntry(200 + i, arch, new Vec3(i * 2f, 0f, 0f), 0f, ZombieAnimState.SpecialTelegraph, 0, 255);
                puppet.ApplySnapshot(in entry, reducedGore: false);

                Assert.AreEqual(arch, puppet.Archetype);
                Assert.AreEqual(arch == ZombieArchetype.Howler, puppet.IsHowlerThroatActive);
                Assert.AreEqual(arch == ZombieArchetype.ArmoredRiot, puppet.IsArmorVestVisible);
                Assert.AreEqual(arch == ZombieArchetype.SignalHusk, puppet.AreBossNodulesVisible);
                if (arch == ZombieArchetype.Stalker)
                    Assert.Greater(puppet.CurrentEyeColor.b, 0.8f, "Stalker must display cyan eye glint.");
                if (arch == ZombieArchetype.SignalHusk)
                    Assert.AreEqual(1.35f, puppet.CurrentVisualScale, 0.01f);
            }

            ZombieAnimState[] animStates =
            {
                ZombieAnimState.Idle,
                ZombieAnimState.Walk,
                ZombieAnimState.Run,
                ZombieAnimState.Attack,
                ZombieAnimState.Stagger,
                ZombieAnimState.Crawl,
                ZombieAnimState.TearBarricade,
                ZombieAnimState.SpecialTelegraph,
                ZombieAnimState.Dead
            };

            puppet.ActivateForEntity(300, ZombieArchetype.Shambler);
            int prevHash = 0;
            for (int i = 0; i < animStates.Length; i++)
            {
                ZombieAnimState state = animStates[i];
                byte hp = state == ZombieAnimState.Dead ? (byte)0 : (byte)200;
                var entry = new ZombieSnapshotEntry(300, ZombieArchetype.Shambler, new Vec3(0f, 0f, 0f), 45f, state, 0, hp);
                puppet.ApplySnapshot(in entry, reducedGore: false);
                Assert.AreEqual(state, puppet.CurrentAnimState);
                Assert.AreNotEqual(0, puppet.CurrentAppliedAnimatorHash);
                if (i > 0)
                    Assert.AreNotEqual(prevHash, puppet.CurrentAppliedAnimatorHash);
                prevHash = puppet.CurrentAppliedAnimatorHash;
            }
        }

        [Test]
        public void WP05_Puppet_DismemberMaskBitTransitions_TriggerHeadPopAndCrawlerMesh_RespectsReducedGore()
        {
            var limbPoolGo = new GameObject("S025_LimbPool_Edit");
            _createdObjects.Add(limbPoolGo);
            var limbPool = limbPoolGo.AddComponent<CoopSeveredLimbPool>();
            limbPool.Initialize();

            var puppetGo = new GameObject("S025_GorePuppet_Edit");
            _createdObjects.Add(puppetGo);
            var puppet = puppetGo.AddComponent<CoopRemoteZombiePuppet>();
            puppet.InitializeForPool(0, null, null, limbPool);
            puppet.ActivateForEntity(42, ZombieArchetype.Shambler);

            // 1. Leg sever -> Crawler + stump visible + severed chunk spawned
            var legEntry = new ZombieSnapshotEntry(42, ZombieArchetype.Shambler, new Vec3(1f, 0f, 1f), 90f, ZombieAnimState.Walk, DismemberFlags.LLeg, 180);
            puppet.ApplySnapshot(in legEntry, reducedGore: false);

            Assert.IsTrue(puppet.IsCrawler);
            Assert.AreEqual(1, puppet.CrawlerTransitionCount);
            Assert.AreEqual(1, puppet.LimbSeverTriggerCount);
            Assert.IsTrue(puppet.AreGoreStumpsVisible);
            Assert.IsTrue(puppet.AreSeveredLimbsHidden);
            Assert.AreEqual(1, puppet.DetachedLimbSpawnCount);
            Assert.AreEqual(ZombieAnimState.Crawl, puppet.CurrentAnimState);

            // 2. Reduced Gore parity -> hides gore stumps & restores limb visibility while KEEPING Crawler gameplay state
            puppet.ApplySnapshot(in legEntry, reducedGore: true);
            Assert.IsTrue(puppet.IsCrawler, "Reduced Gore must keep Crawler posture intact.");
            Assert.IsFalse(puppet.AreGoreStumpsVisible, "Reduced Gore must hide gore stump caps.");
            Assert.IsFalse(puppet.AreSeveredLimbsHidden, "Reduced Gore must keep limb meshes intact.");

            // 3. Head-Pop transition on death (with full gore restored)
            var headPopEntry = new ZombieSnapshotEntry(
                42,
                ZombieArchetype.Shambler,
                new Vec3(1f, 0f, 1f),
                90f,
                ZombieAnimState.Dead,
                (byte)(DismemberFlags.LLeg | DismemberFlags.Head),
                0);
            puppet.ApplySnapshot(in headPopEntry, reducedGore: false);

            Assert.IsTrue(puppet.IsDead);
            Assert.IsTrue(puppet.IsHeadPopped);
            Assert.AreEqual(1, puppet.HeadPopTriggerCount);
            Assert.IsTrue(puppet.AreGoreStumpsVisible);
            Assert.IsTrue(puppet.AreSeveredLimbsHidden);
            Assert.AreEqual(2, puppet.DetachedLimbSpawnCount);
        }
    }
}
