using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopDismembermentCrawlerPlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        private readonly List<NavMeshSurface> _surfaces = new List<NavMeshSurface>();
        private bool _originalGraphicGore;

        [SetUp]
        public void SetUp()
        {
            _originalGraphicGore = ZombieGorePreference.GraphicGoreEnabled;
            CoopGoreSettings.ResetForTests();
            ZombieGorePreference.SetGraphicGoreEnabled(true);
            CoopGoreSettings.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            CoopSeveredLimbPool.Instance?.ClearAllLimbs();
            ZombieDetachedPartPool.HideAll();
            CoopGoreSettings.ResetForTests();
            if (ZombieGorePreference.GraphicGoreEnabled != _originalGraphicGore)
                ZombieGorePreference.SetGraphicGoreEnabled(_originalGraphicGore);

            for (int i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i] != null)
                    _surfaces[i].RemoveData();
            }
            _surfaces.Clear();

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private CoopZombieMatchController CreateMatchController(string name = "S014TestMatch")
        {
            var go = Track(new GameObject(name));
            return go.AddComponent<CoopZombieMatchController>();
        }

        private GameObject CreateNavMeshFloor(string name = "S014TestNavFloor")
        {
            var envRoot = Track(new GameObject(name));
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "NavFloor";
            floor.transform.SetParent(envRoot.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(60f, 1f, 60f);

            Physics.SyncTransforms();

            var surface = envRoot.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            _surfaces.Add(surface);

            return envRoot;
        }

        private struct TestZombieRig
        {
            public GameObject Root;
            public CoopZombieAgent Agent;
            public ZombieRuntimeAdapter Adapter;
            public CoopDismembermentBridge Bridge;
            public NavMeshAgent NavAgent;
            public Transform HeadBone;
            public Transform LeftArmBone;
            public Transform RightArmBone;
            public Transform LeftLegBone;
            public Transform RightLegBone;
            public Dictionary<HitZoneKind, CoopZombieHitbox> Hitboxes;
        }

        private TestZombieRig CreateHybridS014Zombie(
            string name,
            Vector3 position,
            ZombieArchetype archetype,
            float maxHp,
            CoopZombieMatchController match,
            CoopPolygonThemeCatalog catalog = null,
            bool addNavMeshAgent = false)
        {
            var go = Track(new GameObject(name));
            go.transform.position = position;

            NavMeshAgent nav = null;
            if (addNavMeshAgent)
            {
                nav = go.AddComponent<NavMeshAgent>();
                nav.radius = 0.35f;
                nav.height = 1.8f;
                nav.stoppingDistance = 1.45f;
                nav.autoRepath = false;
            }

            var health = go.AddComponent<ZombieHealth>();
            go.AddComponent<ZombieDismemberment>();
            var agent = go.AddComponent<CoopZombieAgent>();
            var adapter = go.AddComponent<ZombieRuntimeAdapter>();

            // Build KevinIglesias bone hierarchy + dummy renderer so CoopZombieAgent treats it as a rigged model
            var hips = new GameObject("B-hips").transform;
            hips.SetParent(go.transform, false);
            hips.localPosition = new Vector3(0f, 0.9f, 0f);

            var spine = new GameObject("B-spine").transform;
            spine.SetParent(hips, false);
            spine.localPosition = new Vector3(0f, 0.2f, 0f);

            var chest = new GameObject("B-chest").transform;
            chest.SetParent(spine, false);
            chest.localPosition = new Vector3(0f, 0.25f, 0f);

            var neck = new GameObject("B-neck").transform;
            neck.SetParent(chest, false);
            neck.localPosition = new Vector3(0f, 0.2f, 0f);

            var head = new GameObject("B-head").transform;
            head.SetParent(neck, false);
            head.localPosition = new Vector3(0f, 0.1f, 0f);

            var shoulderL = new GameObject("B-shoulder.L").transform;
            shoulderL.SetParent(chest, false);
            shoulderL.localPosition = new Vector3(-0.22f, 0.1f, 0f);

            var upperArmL = new GameObject("B-upper_arm.L").transform;
            upperArmL.SetParent(shoulderL, false);
            upperArmL.localPosition = new Vector3(-0.10f, -0.05f, 0f);

            var shoulderR = new GameObject("B-shoulder.R").transform;
            shoulderR.SetParent(chest, false);
            shoulderR.localPosition = new Vector3(0.22f, 0.1f, 0f);

            var upperArmR = new GameObject("B-upper_arm.R").transform;
            upperArmR.SetParent(shoulderR, false);
            upperArmR.localPosition = new Vector3(0.10f, -0.05f, 0f);

            var thighL = new GameObject("B-thigh.L").transform;
            thighL.SetParent(hips, false);
            thighL.localPosition = new Vector3(-0.12f, -0.1f, 0f);

            var shinL = new GameObject("B-shin.L").transform;
            shinL.SetParent(thighL, false);
            shinL.localPosition = new Vector3(0f, -0.40f, 0f);

            var thighR = new GameObject("B-thigh.R").transform;
            thighR.SetParent(hips, false);
            thighR.localPosition = new Vector3(0.12f, -0.1f, 0f);

            var shinR = new GameObject("B-shin.R").transform;
            shinR.SetParent(thighR, false);
            shinR.localPosition = new Vector3(0f, -0.40f, 0f);

            var meshGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            meshGo.name = "RigBodyProxy";
            UnityEngine.Object.DestroyImmediate(meshGo.GetComponent<Collider>());
            meshGo.transform.SetParent(chest, false);
            meshGo.transform.localScale = new Vector3(0.35f, 0.45f, 0.20f);

            // 6 anatomical hitboxes (+ BossNodule for SignalHusk)
            var hitboxes = new Dictionary<HitZoneKind, CoopZombieHitbox>
            {
                [HitZoneKind.Torso] = AddHitboxChild(go.transform, "Hitbox_Torso", new Vector3(0f, 1.00f, 0f), 0.26f, 0.85f, isSphere: false, health, DamageRegion.Body, 1.0f, ZombieBodyPart.Torso),
                [HitZoneKind.Head] = AddHitboxChild(go.transform, "Hitbox_Head", new Vector3(0f, 1.62f, 0f), 0.19f, 0f, isSphere: true, health, DamageRegion.Head, 2.0f, ZombieBodyPart.Head),
                [HitZoneKind.LeftArm] = AddHitboxChild(go.transform, "Hitbox_LeftArm", new Vector3(-0.32f, 1.18f, 0f), 0.10f, 0.62f, isSphere: false, health, DamageRegion.Body, BalanceCatalog.ArmDamageMultiplier, ZombieBodyPart.LeftArm),
                [HitZoneKind.RightArm] = AddHitboxChild(go.transform, "Hitbox_RightArm", new Vector3(0.32f, 1.18f, 0f), 0.10f, 0.62f, isSphere: false, health, DamageRegion.Body, BalanceCatalog.ArmDamageMultiplier, ZombieBodyPart.RightArm),
                [HitZoneKind.LeftLeg] = AddHitboxChild(go.transform, "Hitbox_LeftLeg", new Vector3(-0.12f, 0.42f, 0f), 0.12f, 0.78f, isSphere: false, health, DamageRegion.Body, BalanceCatalog.LegDamageMultiplier, ZombieBodyPart.LeftLeg),
                [HitZoneKind.RightLeg] = AddHitboxChild(go.transform, "Hitbox_RightLeg", new Vector3(0.12f, 0.42f, 0f), 0.12f, 0.78f, isSphere: false, health, DamageRegion.Body, BalanceCatalog.LegDamageMultiplier, ZombieBodyPart.RightLeg)
            };

            if (archetype == ZombieArchetype.SignalHusk)
            {
                hitboxes[HitZoneKind.BossNodule] = AddHitboxChild(
                    go.transform, "Hitbox_BossNodule", new Vector3(0f, 1.42f, -0.26f),
                    0.22f, 0f, isSphere: true, health, DamageRegion.Head,
                    BalanceCatalog.SignalHuskNoduleMultiplier, ZombieBodyPart.Torso);
            }

            var bridge = go.AddComponent<CoopDismembermentBridge>();

            ZombieArchetypeSpec spec = match.Catalog.Zombies[archetype];
            agent.Initialize(
                Mathf.Abs(name.GetHashCode() % 10000) + 100,
                archetype,
                maxHp,
                spec,
                match,
                barricade: null,
                targetPlayer: match.transform,
                catalog: catalog);

            return new TestZombieRig
            {
                Root = go,
                Agent = agent,
                Adapter = adapter,
                Bridge = bridge,
                NavAgent = nav,
                HeadBone = head,
                LeftArmBone = upperArmL,
                RightArmBone = upperArmR,
                LeftLegBone = shinL,
                RightLegBone = shinR,
                Hitboxes = hitboxes
            };
        }

        private static CoopZombieHitbox AddHitboxChild(
            Transform parent,
            string childName,
            Vector3 localPos,
            float radius,
            float height,
            bool isSphere,
            ZombieHealth health,
            DamageRegion region,
            float mult,
            ZombieBodyPart part)
        {
            var hbGo = new GameObject(childName);
            hbGo.transform.SetParent(parent, false);
            hbGo.transform.localPosition = localPos;

            Collider col;
            if (isSphere)
            {
                var sc = hbGo.AddComponent<SphereCollider>();
                sc.radius = radius;
                col = sc;
            }
            else
            {
                var cc = hbGo.AddComponent<CapsuleCollider>();
                cc.radius = radius;
                cc.height = height;
                cc.direction = 1;
                col = cc;
            }

            var hb = hbGo.AddComponent<CoopZombieHitbox>();
            hbGo.AddComponent<ZombieHitRegion>().Configure(health, region, mult, col, part);
            return hb;
        }

        [UnityTest]
        public IEnumerator WP01_PerLimbHitboxes_AllSixZonesBoundAndSeveredLimbColliderDisables()
        {
            CoopZombieMatchController match = CreateMatchController("WP01_Match");
            yield return null;

            TestZombieRig shambler = CreateHybridS014Zombie("WP01_Shambler", new Vector3(0f, 0f, 5f), ZombieArchetype.Shambler, 200f, match);
            TestZombieRig husk = CreateHybridS014Zombie("WP01_Husk", new Vector3(4f, 0f, 5f), ZombieArchetype.SignalHusk, 1000f, match);
            yield return null;

            HitZoneKind[] sixZones =
            {
                HitZoneKind.Head, HitZoneKind.Torso,
                HitZoneKind.LeftArm, HitZoneKind.RightArm,
                HitZoneKind.LeftLeg, HitZoneKind.RightLeg
            };

            for (int i = 0; i < sixZones.Length; i++)
            {
                CoopZombieHitbox hb = shambler.Hitboxes[sixZones[i]];
                Assert.That(hb.Agent, Is.SameAs(shambler.Agent));
                Assert.That(hb.Zone, Is.EqualTo(sixZones[i]));
                Assert.That(hb.GetComponent<Collider>().enabled, Is.True);
            }

            Assert.That(husk.Hitboxes[HitZoneKind.BossNodule].Agent, Is.SameAs(husk.Agent));
            Assert.That(husk.Hitboxes[HitZoneKind.BossNodule].Zone, Is.EqualTo(HitZoneKind.BossNodule));

            // Sever LeftArm (40% of 200 = 80)
            bool killed = shambler.Agent.ApplyDamage(
                80, HitZoneKind.LeftArm, isHeadshot: false, AmmoModType.None, attacker: null,
                shambler.Hitboxes[HitZoneKind.LeftArm].transform.position, Vector3.forward, out DismemberHitOutcome outcome);

            Assert.That(killed, Is.False);
            Assert.That(outcome.LimbSevered, Is.True);
            Assert.That(outcome.NewlySeveredFlag, Is.EqualTo(DismemberFlags.LArm));
            Assert.That(shambler.Agent.DismemberMask, Is.EqualTo(DismemberFlags.LArm));
            Assert.That(shambler.Hitboxes[HitZoneKind.LeftArm].GetComponent<Collider>().enabled, Is.False);
            Assert.That(shambler.Hitboxes[HitZoneKind.Torso].GetComponent<Collider>().enabled, Is.True);
            Assert.That(shambler.Hitboxes[HitZoneKind.RightArm].GetComponent<Collider>().enabled, Is.True);

            // Hitting LeftArm again must not re-sever
            shambler.Agent.ApplyDamage(
                20, HitZoneKind.LeftArm, isHeadshot: false, AmmoModType.None, attacker: null,
                shambler.Hitboxes[HitZoneKind.LeftArm].transform.position, Vector3.forward, out DismemberHitOutcome repeat);
            Assert.That(repeat.LimbSevered, Is.False);
            Assert.That(repeat.NewlySeveredFlag, Is.EqualTo(DismemberFlags.None));
        }

        [UnityTest]
        public IEnumerator WP02_Leg45PercentThreshold_ConvertsLivingZombieTo085MpsCrawlerAndLowersHitboxes()
        {
            CreateNavMeshFloor("WP02_LegFloor");
            CoopZombieMatchController match = CreateMatchController("WP02_LegMatch");
            yield return null;

            TestZombieRig runner = CreateHybridS014Zombie(
                "WP02_Runner", new Vector3(0f, 0f, 5f), ZombieArchetype.Runner, 200f, match, addNavMeshAgent: true);
            yield return null;

            float initialHeadY = runner.Hitboxes[HitZoneKind.Head].transform.localPosition.y;
            float initialTorsoY = runner.Hitboxes[HitZoneKind.Torso].transform.localPosition.y;
            Assert.That(initialHeadY, Is.GreaterThan(1.4f));
            Assert.That(initialTorsoY, Is.GreaterThan(0.8f));

            // 45% of 200 HP = 90 damage (non-lethal)
            bool killed = runner.Agent.ApplyDamage(
                90, HitZoneKind.LeftLeg, isHeadshot: false, AmmoModType.None, attacker: null,
                runner.Hitboxes[HitZoneKind.LeftLeg].transform.position, Vector3.forward, out DismemberHitOutcome outcome);
            yield return null;

            Assert.That(killed, Is.False);
            Assert.That(outcome.LimbSevered, Is.True);
            Assert.That(outcome.NewlySeveredFlag, Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(outcome.ConvertedToCrawler, Is.True);
            Assert.That(runner.Agent.IsAlive, Is.True);
            Assert.That(runner.Agent.IsCrawler, Is.True);
            Assert.That(runner.Agent.CurrentAnimState, Is.EqualTo(ZombieAnimState.Crawl));
            Assert.That(runner.Agent.EffectiveMoveSpeedMeters, Is.EqualTo(BalanceCatalog.CrawlerMoveSpeedMps).Within(0.001f));
            Assert.That(runner.NavAgent.speed, Is.EqualTo(BalanceCatalog.CrawlerMoveSpeedMps).Within(0.001f));
            Assert.That(runner.NavAgent.height, Is.EqualTo(0.65f).Within(0.01f));
            Assert.That(runner.Hitboxes[HitZoneKind.Head].transform.localPosition.y, Is.LessThan(0.55f));
            Assert.That(runner.Hitboxes[HitZoneKind.Torso].transform.localPosition.y, Is.LessThan(0.45f));
            Assert.That(runner.Hitboxes[HitZoneKind.LeftLeg].GetComponent<Collider>().enabled, Is.False);
            Assert.That(runner.Bridge.AreGoreStumpsVisible, Is.True);
            Assert.That(runner.Bridge.AreSeveredBonesCollapsed, Is.True);
            Assert.That(runner.LeftLegBone.localScale, Is.EqualTo(Vector3.zero));

            // Verify 5%-HP leg hit severs leg into living Crawler at 1 HP without dying (Brain-Death Only)
            TestZombieRig lowHpShambler = CreateHybridS014Zombie(
                "WP02_LowHpShambler", new Vector3(3f, 0f, 5f), ZombieArchetype.Shambler, 100f, match);
            lowHpShambler.Agent.ApplyDamage(95, HitZoneKind.Torso, isHeadshot: false, AmmoModType.None, attacker: null);
            bool legHitKilled = lowHpShambler.Agent.ApplyDamage(
                50, HitZoneKind.RightLeg, isHeadshot: false, AmmoModType.None, attacker: null,
                lowHpShambler.Hitboxes[HitZoneKind.RightLeg].transform.position, Vector3.forward, out DismemberHitOutcome legOutcome);

            Assert.That(legHitKilled, Is.False);
            Assert.That(legOutcome.Killed, Is.False);
            Assert.That(legOutcome.LimbSevered, Is.True);
            Assert.That(legOutcome.ConvertedToCrawler, Is.True);
            Assert.That(legOutcome.IsCrawler, Is.True);
            Assert.That(lowHpShambler.Agent.IsAlive, Is.True);
            Assert.That(lowHpShambler.Agent.IsCrawler, Is.True);
            Assert.That(lowHpShambler.Agent.CurrentHealth, Is.EqualTo(CoopDismembermentState.MinNonBrainSurvivalHealth).Within(0.01f));

            bool headFinish = lowHpShambler.Agent.ApplyDamage(
                20, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, attacker: null,
                lowHpShambler.Hitboxes[HitZoneKind.Head].transform.position, Vector3.forward, out DismemberHitOutcome headKillOutcome);
            Assert.That(headFinish, Is.True);
            Assert.That(headKillOutcome.Killed, Is.True);
            Assert.That(headKillOutcome.IsCrawler, Is.False);
            Assert.That(lowHpShambler.Agent.IsAlive, Is.False);
            Assert.That(lowHpShambler.Agent.IsCrawler, Is.False);
        }

        [UnityTest]
        public IEnumerator WP02_Arm40PercentThreshold_SeversArmAndReducesMeleeReachBy15Percent()
        {
            CoopZombieMatchController match = CreateMatchController("WP02_ArmMatch");
            yield return null;

            TestZombieRig shambler = CreateHybridS014Zombie("WP02_ArmShambler", new Vector3(0f, 0f, 5f), ZombieArchetype.Shambler, 200f, match);
            yield return null;

            Assert.That(shambler.Agent.EffectiveMeleeReachMeters, Is.EqualTo(CoopZombieAgent.BaseMeleeReachMeters).Within(0.001f));

            bool killed = shambler.Agent.ApplyDamage(
                80, HitZoneKind.RightArm, isHeadshot: false, AmmoModType.None, attacker: null,
                shambler.Hitboxes[HitZoneKind.RightArm].transform.position, Vector3.forward, out DismemberHitOutcome outcome);
            yield return null;

            Assert.That(killed, Is.False);
            Assert.That(outcome.LimbSevered, Is.True);
            Assert.That(outcome.NewlySeveredFlag, Is.EqualTo(DismemberFlags.RArm));
            Assert.That(shambler.Agent.IsCrawler, Is.False);
            Assert.That(shambler.Agent.EffectiveMeleeReachMeters,
                Is.EqualTo(CoopZombieAgent.BaseMeleeReachMeters * BalanceCatalog.ArmSeverMeleeReachMultiplier).Within(0.001f));
            Assert.That(shambler.Hitboxes[HitZoneKind.RightArm].GetComponent<Collider>().enabled, Is.False);
            Assert.That(shambler.Bridge.AreGoreStumpsVisible, Is.True);
            Assert.That(shambler.Bridge.AreSeveredBonesCollapsed, Is.True);
            Assert.That(shambler.RightArmBone.localScale, Is.EqualTo(Vector3.zero));
            Assert.That(CoopSeveredLimbPool.Instance, Is.Not.Null);
            Assert.That(CoopSeveredLimbPool.Instance.ActiveLimbCount, Is.GreaterThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator WP03_LethalHeadPop_DetachesFractureMeshAwards100SpWith40CritBonusAndZeroDoubleAward()
        {
            CoopZombieMatchController match = CreateMatchController("WP03_HeadPopMatch");
            yield return null;

            int startingSp = match.GetLocalLedger().SignalPoints;
            TestZombieRig shambler = CreateHybridS014Zombie("WP03_Shambler", new Vector3(0f, 0f, 5f), ZombieArchetype.Shambler, 200f, match);
            yield return null;

            bool killed = shambler.Agent.ApplyDamage(
                250, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, attacker: null,
                shambler.Hitboxes[HitZoneKind.Head].transform.position, Vector3.forward, out DismemberHitOutcome outcome);

            Assert.That(killed, Is.True);
            Assert.That(outcome.HeadPopped, Is.True);
            Assert.That(outcome.HeadPopBonusSp, Is.EqualTo(BalanceCatalog.HeadPopCritBonusSp));
            Assert.That(BalanceCatalog.BodyKillSpReward + outcome.HeadPopBonusSp, Is.EqualTo(BalanceCatalog.HeadshotKillSpReward));
            Assert.That(shambler.Bridge.LastDetachedLimbRoot, Is.Not.Null);
            GameObject detachedHead = shambler.Bridge.LastDetachedLimbRoot;

            int spAfterKill = match.GetLocalLedger().SignalPoints - startingSp;
            Assert.That(spAfterKill, Is.EqualTo(BalanceCatalog.HeadshotKillSpReward));

            // Attempt duplicate ApplyDamage on already-dead zombie -> zero double award
            bool secondKill = shambler.Agent.ApplyDamage(
                250, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, attacker: null,
                Vector3.zero, Vector3.forward, out DismemberHitOutcome duplicateOutcome);
            Assert.That(secondKill, Is.False);
            Assert.That(duplicateOutcome.HeadPopBonusSp, Is.EqualTo(0));
            Assert.That(match.GetLocalLedger().SignalPoints - startingSp, Is.EqualTo(BalanceCatalog.HeadshotKillSpReward));

            // Even after Destroy(zombie) settles on the next frame, pooled detached head survives cleanly!
            yield return null;

            Assert.That(shambler.Root == null, Is.True, "Killed zombie GameObject should be destroyed.");
            Assert.That(detachedHead != null, Is.True, "Detached head chunk must survive zombie destruction.");
            Assert.That(detachedHead.activeInHierarchy, Is.True);
            Assert.That(detachedHead.layer, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator WP04_SeveredLimbPool_EnforcesStrict24FifoEvictionAutoDespawnAndZeroRuntimeAlloc()
        {
            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(80f, 1f, 80f);
            Physics.SyncTransforms();

            var poolGo = Track(new GameObject("WP04_SeveredLimbPool"));
            var pool = poolGo.AddComponent<CoopSeveredLimbPool>();
            pool.Initialize(null);
            yield return null;

            Assert.That(CoopSeveredLimbPool.MaxSeveredLimbs, Is.EqualTo(24));

            var spawnedRoots = new GameObject[30];
            for (int i = 0; i < 30; i++)
            {
                bool ok = pool.TrySpawnSeveredLimb(
                    (i % 3 == 0) ? DismemberFlags.Head : ((i % 2 == 0) ? DismemberFlags.LLeg : DismemberFlags.LArm),
                    new Vector3((i % 6) * 0.5f, 1.5f, 4f),
                    Quaternion.identity,
                    Vector3.forward,
                    Color.gray,
                    BalanceCatalog.SeveredLimbLifetimeSeconds,
                    out spawnedRoots[i]);
                Assert.That(ok, Is.True);
                Assert.That(spawnedRoots[i], Is.Not.Null);
                Assert.That(spawnedRoots[i].layer, Is.EqualTo(2));
            }

            Assert.That(pool.ActiveLimbCount, Is.EqualTo(24));
            Assert.That(pool.EvictionCount, Is.EqualTo(6));
            Assert.That(pool.TotalSpawnedCount, Is.EqualTo(30));

            for (int i = 0; i < 6; i++)
                Assert.That(spawnedRoots[24 + i], Is.SameAs(spawnedRoots[i]), $"Spawn {24 + i} must FIFO-reuse oldest slot {i}.");
            for (int i = 6; i < 30; i++)
                Assert.That(spawnedRoots[i].activeSelf, Is.True, $"Recent slot {i} should remain active.");

            // Auto-despawn after 12s lifetime
            pool.StepSimulation(6.5f);
            pool.StepSimulation(6.5f);
            Assert.That(pool.ActiveLimbCount, Is.EqualTo(0));

            // Warmup steady-state path before measuring GC allocations
            for (int w = 0; w < 24; w++)
            {
                pool.TrySpawnSeveredLimb(DismemberFlags.RArm, new Vector3(0f, 2f, 2f), Quaternion.identity, Vector3.forward, Color.white, 12f, out _);
                pool.StepSimulation(0.016f);
            }

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 30; i++)
            {
                pool.TrySpawnSeveredLimb(DismemberFlags.LLeg, new Vector3(0f, 2f, 2f), Quaternion.identity, Vector3.forward, Color.white, 12f, out _);
                pool.StepSimulation(0.016f);
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "CoopSeveredLimbPool steady-state spawn + step must allocate 0 bytes.");
        }

        [UnityTest]
        public IEnumerator WP05_ReducedGore_SuppressesLimbsAndBloodBeforeAndMidMatch_WhileKeepingCrawler100PercentIntact()
        {
            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(60f, 1f, 60f);
            Physics.SyncTransforms();

            var vfxGo = Track(new GameObject("WP05_VfxHost"));
            var vfxPool = vfxGo.AddComponent<CoopVfxPoolManager>();
            vfxPool.Initialize(null);
            var vfxBridge = vfxGo.AddComponent<CoopVfxBridge>();
            vfxBridge.Configure(vfxPool);

            CoopZombieMatchController match = CreateMatchController("WP05_Match");
            yield return null;

            // Toggle Reduced Gore ON before sever
            CoopGoreSettings.SetReducedGore(true);

            TestZombieRig shambler = CreateHybridS014Zombie("WP05_Shambler", new Vector3(0f, 0f, 5f), ZombieArchetype.Shambler, 200f, match);
            yield return null;

            bool killed = shambler.Agent.ApplyDamage(
                90, HitZoneKind.LeftLeg, isHeadshot: false, AmmoModType.None, attacker: null,
                shambler.Hitboxes[HitZoneKind.LeftLeg].transform.position, Vector3.forward, out DismemberHitOutcome outcome);
            yield return null;

            // Gameplay crawler state is 100% intact, gore visuals are completely suppressed
            Assert.That(killed, Is.False);
            Assert.That(outcome.ConvertedToCrawler, Is.True);
            Assert.That(shambler.Agent.IsCrawler, Is.True);
            Assert.That(shambler.Agent.DismemberMask, Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(shambler.Agent.EffectiveMoveSpeedMeters, Is.EqualTo(BalanceCatalog.CrawlerMoveSpeedMps).Within(0.001f));
            Assert.That(shambler.Hitboxes[HitZoneKind.LeftLeg].GetComponent<Collider>().enabled, Is.False);
            Assert.That(shambler.Hitboxes[HitZoneKind.Head].transform.localPosition.y, Is.LessThan(0.55f));

            Assert.That(match.SeveredLimbPool.ActiveLimbCount, Is.EqualTo(0));
            Assert.That(vfxPool.ActiveBloodImpacts, Is.GreaterThan(0));
            Assert.That(vfxPool.ActiveBloodDecals, Is.EqualTo(0));
            Assert.That(vfxPool.LastImpactUsedReducedGoreDust, Is.True);
            Assert.That(shambler.Bridge.AreGoreStumpsVisible, Is.False);
            Assert.That(shambler.Bridge.AreSeveredBonesCollapsed, Is.False);
            Assert.That(shambler.LeftLegBone.localScale, Is.EqualTo(Vector3.one));

            // Toggle Reduced Gore OFF mid-match -> stump cap & collapsed bone appear immediately
            CoopGoreSettings.SetReducedGore(false);
            yield return null;

            Assert.That(shambler.Bridge.AreGoreStumpsVisible, Is.True);
            Assert.That(shambler.Bridge.AreSeveredBonesCollapsed, Is.True);
            Assert.That(shambler.LeftLegBone.localScale, Is.EqualTo(Vector3.zero));
            Assert.That(shambler.Agent.IsCrawler, Is.True);
            Assert.That(shambler.Agent.DismemberMask, Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(shambler.Agent.EffectiveMoveSpeedMeters, Is.EqualTo(BalanceCatalog.CrawlerMoveSpeedMps).Within(0.001f));

            // Toggle Reduced Gore back ON mid-match -> stump hides & bone restores cleanly, gameplay unchanged
            CoopGoreSettings.SetReducedGore(true);
            yield return null;

            Assert.That(shambler.Bridge.AreGoreStumpsVisible, Is.False);
            Assert.That(shambler.Bridge.AreSeveredBonesCollapsed, Is.False);
            Assert.That(shambler.LeftLegBone.localScale, Is.EqualTo(Vector3.one));
            Assert.That(shambler.Agent.IsCrawler, Is.True);
            Assert.That(shambler.Agent.DismemberMask, Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(shambler.Hitboxes[HitZoneKind.LeftLeg].GetComponent<Collider>().enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator WP06_EndToEndBallisticsAndRemoteSnapshotSync_PropagatesDismemberMaskAndCrawlerState()
        {
            CoopZombieMatchController match = CreateMatchController("WP06_Match");

            var playerGo = Track(new GameObject("WP06_Player"));
            playerGo.AddComponent<CharacterController>();
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var cam = camGo.AddComponent<Camera>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, null);
            var weaponAdapter = playerGo.AddComponent<WeaponRuntimeAdapter>();

            yield return null;

            BalanceCatalog catalog = match.Catalog;
            var loadout = new CoopWeaponLoadout(catalog);
            weaponAdapter.BindLoadout(loadout, catalog, match.Escrow.GetPlayer(match.LocalPlayerId), player);
            player.Initialize(match, catalog);

            // MK14 Scout deals 88 base body dmg; 88 * 0.80f leg multiplier = 70 dmg (>= 45% of 150 HP = 67.5)
            TestZombieRig target = CreateHybridS014Zombie("WP06_BallisticTarget", new Vector3(0f, 0f, 6f), ZombieArchetype.Shambler, 150f, match);
            target.Root.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            yield return null;

            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            weaponAdapter.EquipWeapon(new WeaponId("wpn_mk14_scout"), OverclockTier.Tier0, AmmoModType.None, 0);
            weaponAdapter.SetAiming(true);

            Vector3 legTarget = target.Hitboxes[HitZoneKind.LeftLeg].transform.position;
            Vector3 eyeOrigin = new Vector3(legTarget.x, legTarget.y, 0f);
            bool firedLeg = weaponAdapter.TryFire(1u, eyeOrigin, Vector3.forward, out CoopWeaponShotResult legShot);
            yield return null;

            Assert.That(firedLeg, Is.True);
            Assert.That(weaponAdapter.Ballistics.GetResult(0).Dismembered, Is.True);
            Assert.That(legShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.KillOrDismember));
            Assert.That(target.Agent.DismemberMask, Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(target.Agent.IsCrawler, Is.True);
            Assert.That(target.Agent.CurrentHealth, Is.EqualTo(80f).Within(0.01f));

            // Advance cooldown, sync lowered Crawler colliders, then fire lethal MK14 headshot -> Head-Pop!
            weaponAdapter.TickDriver(0.35f, hasQuickHands: false);
            Physics.SyncTransforms();
            Vector3 crawlerHeadPos = target.Hitboxes[HitZoneKind.Head].transform.position;
            Vector3 headOrigin = new Vector3(crawlerHeadPos.x, crawlerHeadPos.y, 0f);
            bool firedHead = weaponAdapter.TryFire(2u, headOrigin, Vector3.forward, out CoopWeaponShotResult headShot);
            yield return null;

            Assert.That(firedHead, Is.True);
            Assert.That(weaponAdapter.Ballistics.GetResult(0).HeadPopped, Is.True);
            Assert.That(weaponAdapter.Ballistics.GetResult(0).Killed, Is.True);
            Assert.That(headShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.KillOrDismember));

            // Remote client snapshot propagation (with reducedGore = false, then another with reducedGore = true)
            TestZombieRig remoteGoreOn = CreateHybridS014Zombie("WP06_RemoteGoreOn", new Vector3(5f, 0f, 6f), ZombieArchetype.Runner, 150f, match);
            remoteGoreOn.Agent.SetHostAuthority(false);
            int detachedBefore = remoteGoreOn.Bridge.DetachedLimbSpawnCount;

            byte remoteMask = (byte)(DismemberFlags.LLeg | DismemberFlags.RArm);
            remoteGoreOn.Agent.ApplyRemoteSnapshot(new Vector3(5f, 0f, 6f), 180f, (byte)ZombieAnimState.Walk, remoteMask, 0.55f, reducedGore: false);
            yield return null;

            Assert.That(remoteGoreOn.Agent.DismemberMask, Is.EqualTo(remoteMask));
            Assert.That(remoteGoreOn.Agent.IsCrawler, Is.True);
            Assert.That(remoteGoreOn.Adapter.DismemberMask, Is.EqualTo(remoteMask));
            Assert.That(remoteGoreOn.Adapter.IsCrawler, Is.True);
            Assert.That(remoteGoreOn.Bridge.DismemberMask, Is.EqualTo(remoteMask));
            Assert.That(remoteGoreOn.Bridge.IsCrawler, Is.True);
            Assert.That(remoteGoreOn.Bridge.DetachedLimbSpawnCount, Is.EqualTo(detachedBefore + 2));
            Assert.That(remoteGoreOn.Bridge.AreGoreStumpsVisible, Is.True);
            Assert.That(remoteGoreOn.Bridge.AreSeveredBonesCollapsed, Is.True);
            Assert.That(remoteGoreOn.Hitboxes[HitZoneKind.LeftLeg].GetComponent<Collider>().enabled, Is.False);
            Assert.That(remoteGoreOn.Hitboxes[HitZoneKind.RightArm].GetComponent<Collider>().enabled, Is.False);

            // Remote zombie with reducedGore = true must still apply Crawler & hitboxes, without spawning limbs or stumps
            TestZombieRig remoteGoreOff = CreateHybridS014Zombie("WP06_RemoteGoreOff", new Vector3(8f, 0f, 6f), ZombieArchetype.Runner, 150f, match);
            remoteGoreOff.Agent.SetHostAuthority(false);
            remoteGoreOff.Agent.ApplyRemoteSnapshot(new Vector3(8f, 0f, 6f), 180f, (byte)ZombieAnimState.Crawl, DismemberFlags.RLeg, 0.55f, reducedGore: true);
            yield return null;

            Assert.That(remoteGoreOff.Agent.DismemberMask, Is.EqualTo(DismemberFlags.RLeg));
            Assert.That(remoteGoreOff.Agent.IsCrawler, Is.True);
            Assert.That(remoteGoreOff.Bridge.DetachedLimbSpawnCount, Is.EqualTo(0));
            Assert.That(remoteGoreOff.Hitboxes[HitZoneKind.RightLeg].GetComponent<Collider>().enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator BrainDeathOnly_RuntimeZombie_SurvivesMassiveTorsoAndAllLimbSevers_AndDiesOnlyOnBrainDestruction()
        {
            CoopZombieMatchController match = CreateMatchController("BrainDeathMatch");
            yield return null;

            TestZombieRig shambler = CreateHybridS014Zombie(
                "BrainDeath_Shambler", new Vector3(0f, 0f, 5f), ZombieArchetype.Shambler, 200f, match, addNavMeshAgent: true);
            yield return null;

            // 1. Massive torso shots & torso melee reduce HP to 1f floor without killing
            bool killedByTorso = shambler.Agent.ApplyDamage(
                800, HitZoneKind.Torso, isHeadshot: false, AmmoModType.None, attacker: null,
                shambler.Hitboxes[HitZoneKind.Torso].transform.position, Vector3.forward, out DismemberHitOutcome torsoOut);
            Assert.That(killedByTorso, Is.False);
            Assert.That(torsoOut.Killed, Is.False);
            Assert.That(shambler.Agent.IsAlive, Is.True);
            Assert.That(shambler.Agent.CurrentHealth, Is.EqualTo(CoopDismembermentState.MinNonBrainSurvivalHealth).Within(0.01f));

            bool killedByTorsoMelee = shambler.Agent.ApplyMeleeDamage(250, attacker: null, staggerSeconds: 0.2f, Vector3.forward, HitZoneKind.Torso);
            Assert.That(killedByTorsoMelee, Is.False);
            Assert.That(shambler.Agent.IsAlive, Is.True);

            // 2. Severing all 4 limbs leaves zombie alive as a Crawler with Head hitbox intact
            Assert.That(shambler.Agent.ApplyDamage(120, HitZoneKind.LeftArm, false, AmmoModType.None, null), Is.False);
            Assert.That(shambler.Agent.ApplyDamage(120, HitZoneKind.RightArm, false, AmmoModType.None, null), Is.False);
            Assert.That(shambler.Agent.ApplyDamage(120, HitZoneKind.LeftLeg, false, AmmoModType.None, null), Is.False);
            Assert.That(shambler.Agent.ApplyDamage(120, HitZoneKind.RightLeg, false, AmmoModType.None, null), Is.False);

            Assert.That(shambler.Agent.IsAlive, Is.True);
            Assert.That(shambler.Agent.IsCrawler, Is.True);
            Assert.That(shambler.Agent.DismemberMask, Is.EqualTo((byte)(DismemberFlags.AllArms | DismemberFlags.AllLegs)));
            Assert.That(shambler.Hitboxes[HitZoneKind.Head].GetComponent<Collider>().enabled, Is.True);

            // 3. Brain destruction (head-targeted melee or headshot) kills cleanly
            bool killedByHeadMelee = shambler.Agent.ApplyMeleeDamage(50, attacker: null, staggerSeconds: 0.2f, Vector3.forward, HitZoneKind.Head);
            Assert.That(killedByHeadMelee, Is.True);
            Assert.That(shambler.Agent.IsDead, Is.True);
            Assert.That(shambler.Agent.WasHeadPopped, Is.True);
        }
    }
}
