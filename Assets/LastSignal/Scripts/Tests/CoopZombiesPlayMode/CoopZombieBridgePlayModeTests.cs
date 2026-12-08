using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopZombieBridgePlayModeTests
    {
        private readonly List<Object> _spawned = new List<Object>();
        private readonly List<NavMeshSurface> _surfaces = new List<NavMeshSurface>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i] != null)
                    _surfaces[i].RemoveData();
            }
            _surfaces.Clear();

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private CoopZombieMatchController CreateMatchController(string name = "TestS013Match")
        {
            var matchGo = Track(new GameObject(name));
            return matchGo.AddComponent<CoopZombieMatchController>();
        }

        private GameObject CreateRuntimeNavMeshArena(out NavMeshSurface surface)
        {
            var envRoot = Track(new GameObject("TestS013NavMeshEnv"));

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "NavFloor";
            floor.transform.SetParent(envRoot.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(50f, 1f, 50f);

            var cover = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cover.name = "NavCoverObstacle";
            cover.transform.SetParent(envRoot.transform, false);
            cover.transform.position = new Vector3(0f, 0.75f, 2f);
            cover.transform.localScale = new Vector3(4f, 1.5f, 2f);

            Physics.SyncTransforms();

            surface = envRoot.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            _surfaces.Add(surface);

            return envRoot;
        }

        private GameObject CreateHybridZombieObject(
            string name,
            Vector3 position,
            bool addLegacyNavigation = true,
            bool addNavMeshAgent = true)
        {
            var go = Track(new GameObject(name));
            go.transform.position = position;

            if (addNavMeshAgent)
            {
                var navAgent = go.AddComponent<NavMeshAgent>();
                navAgent.radius = 0.35f;
                navAgent.height = 1.8f;
                navAgent.stoppingDistance = 1.45f;
                navAgent.autoRepath = false;
            }

            if (addLegacyNavigation)
                go.AddComponent<ZombieNavigation>();

            go.AddComponent<ZombieHealth>();
            go.AddComponent<CoopZombieAgent>();
            go.AddComponent<ZombieRuntimeAdapter>();
            return go;
        }

        [UnityTest]
        public IEnumerator WP01_ZombieRuntimeAdapter_ImplementsDriverAndSyncsWithZombieHealth()
        {
            CoopZombieMatchController match = CreateMatchController("WP01_Match");
            yield return null;

            GameObject zombieGo = CreateHybridZombieObject("WP01_Shambler", new Vector3(0f, 0f, 5f));
            var agent = zombieGo.GetComponent<CoopZombieAgent>();
            var adapter = zombieGo.GetComponent<ZombieRuntimeAdapter>();
            var health = zombieGo.GetComponent<ZombieHealth>();
            var legacyNav = zombieGo.GetComponent<ZombieNavigation>();

            Assert.That(adapter, Is.InstanceOf<ICoopZombieDriver>());
            Assert.That(adapter, Is.InstanceOf<ICoopZombieDriverBinder>());

            ZombieArchetypeSpec spec = match.Catalog.Zombies[ZombieArchetype.Shambler];
            agent.Initialize(101, ZombieArchetype.Shambler, 200f, spec, match, null, match.transform, null);
            yield return null;

            Assert.That(legacyNav.enabled, Is.False, "ZombieRuntimeAdapter must disable legacy ZombieNavigation.");
            Assert.That(health.MaxHealth, Is.EqualTo(200f).Within(0.01f));
            Assert.That(health.CurrentHealth, Is.EqualTo(200f).Within(0.01f));
            Assert.That(adapter.CurrentHp, Is.EqualTo(200f).Within(0.01f));
            Assert.That(adapter.IsAlive, Is.True);

            bool killedNonLethal = agent.ApplyDamage(60, HitZoneKind.Torso, isHeadshot: false, AmmoModType.None, attacker: null);
            Assert.That(killedNonLethal, Is.False);
            Assert.That(agent.CurrentHealth, Is.EqualTo(140f).Within(0.01f));
            Assert.That(adapter.CurrentHp, Is.EqualTo(140f).Within(0.01f));
            Assert.That(health.CurrentHealth, Is.EqualTo(140f).Within(0.01f));

            bool killedLethal = agent.ApplyDamage(200, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, attacker: null);
            Assert.That(killedLethal, Is.True);
            Assert.That(agent.IsDead, Is.True);
            Assert.That(adapter.IsAlive, Is.False);
            Assert.That(health.IsAlive, Is.False);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Dead));
        }

        [UnityTest]
        public IEnumerator WP02_CoopZombieAgent_UsesRuntimeAdapterAnimatorStates_AndSignalHuskHasBossNodule()
        {
            CoopZombieMatchController match = CreateMatchController("WP02_Match");
            yield return null;

#if UNITY_EDITOR
            CoopPolygonThemeCatalog themeCatalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            if (themeCatalog != null && themeCatalog.SignalHuskPrefab != null)
            {
                Assert.That(themeCatalog.ShamblerPrefab, Is.Not.Null);
                Assert.That(themeCatalog.RunnerPrefab, Is.Not.Null);
                Assert.That(themeCatalog.HowlerPrefab, Is.Not.Null);
                Assert.That(themeCatalog.ArmoredRiotPrefab, Is.Not.Null);
                Assert.That(themeCatalog.StalkerPrefab, Is.Not.Null);

                Transform authoredNodule = themeCatalog.SignalHuskPrefab.transform.Find("Hitbox_BossNodule");
                Assert.That(authoredNodule, Is.Not.Null, "Authored PF_Zombie_SignalHusk must contain Hitbox_BossNodule.");
                Assert.That(authoredNodule.GetComponent<CoopZombieHitbox>(), Is.Not.Null);
                Assert.That(authoredNodule.GetComponent<ZombieHitRegion>(), Is.Not.Null);
            }

            RuntimeAnimatorController ac = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                "Assets/LastSignal/Animations/CoopZombies/AC_CoopZombie.controller");
#else
            RuntimeAnimatorController ac = null;
#endif

            GameObject huskGo = CreateHybridZombieObject("WP02_SignalHusk", new Vector3(0f, 0f, 6f), addLegacyNavigation: false);
            var animator = huskGo.AddComponent<Animator>();
            if (ac != null)
                animator.runtimeAnimatorController = ac;

            var agent = huskGo.GetComponent<CoopZombieAgent>();
            var adapter = huskGo.GetComponent<ZombieRuntimeAdapter>();
            ZombieArchetypeSpec huskSpec = match.Catalog.Zombies[ZombieArchetype.SignalHusk];
            agent.Initialize(202, ZombieArchetype.SignalHusk, 850f, huskSpec, match, null, match.transform, null);
            yield return null;

            CoopZombieHitbox[] hitboxes = huskGo.GetComponentsInChildren<CoopZombieHitbox>(true);
            bool foundBossNodule = false;
            for (int i = 0; i < hitboxes.Length; i++)
            {
                if (hitboxes[i] != null && hitboxes[i].Zone == HitZoneKind.BossNodule)
                {
                    foundBossNodule = true;
                    break;
                }
            }
            Assert.That(foundBossNodule, Is.True, "SignalHusk agent must expose a BossNodule hitbox.");

            if (ac != null)
            {
                Assert.That(animator.HasState(0, Animator.StringToHash("Idle")), Is.True);
                Assert.That(animator.HasState(0, Animator.StringToHash("Locomotion")), Is.True);
                Assert.That(animator.HasState(0, Animator.StringToHash("Run")), Is.True);
                Assert.That(animator.HasState(0, Animator.StringToHash("Crawl")), Is.True);
                Assert.That(animator.HasState(0, Animator.StringToHash("Attack")), Is.True);
                Assert.That(animator.HasState(0, Animator.StringToHash("AttackAlternate")), Is.True);
                Assert.That(animator.HasState(0, Animator.StringToHash("Death")), Is.True);
                Assert.That(animator.HasState(0, Animator.StringToHash("FlyingBackDeath")), Is.True);
                Assert.That(animator.layerCount, Is.GreaterThanOrEqualTo(2));
                Assert.That(animator.HasState(1, Animator.StringToHash("HitReact")), Is.True);
            }

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.Idle, 0f, false);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Idle));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.ApproachWindow, 1.8f, false);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Walk));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.ChaseTarget, 5.8f, false);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Run));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.TearBarricade, 0f, false);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.TearBarricade));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.AttackSwing, 0f, false);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Attack));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.Staggered, 0f, false);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Stagger));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.ChaseTarget, 1.8f, true);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Crawl));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.Dead, 0f, false);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Dead));
        }

        [UnityTest]
        public IEnumerator WP03_HostOnlyNavMeshAuthority_DisablesNavMeshAgentOnRemoteClient_AndTimeSlices4BucketsAt10Hz()
        {
            CreateRuntimeNavMeshArena(out _);
            var directorGo = Track(new GameObject("WP03_SpawnDirector"));
            var director = directorGo.AddComponent<CoopWaveSpawnDirector>();
            director.ConfigureAuthority(isHost: true);

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            ZombieArchetypeSpec spec = catalog.Zombies[ZombieArchetype.Shambler];

            var agents = new List<CoopZombieAgent>(8);
            for (int entityId = 1; entityId <= 8; entityId++)
            {
                Vector3 pos = new Vector3((entityId - 4.5f) * 1.5f, 0f, 8f);
                GameObject zGo = CreateHybridZombieObject($"WP03_Zombie_{entityId}", pos);
                var agent = zGo.GetComponent<CoopZombieAgent>();
                agent.Initialize(entityId, ZombieArchetype.Shambler, 100f, spec, null, null, null, null);
                director.RegisterAgent(agent);
                agents.Add(agent);
            }

            yield return null;

            // Verify remote client authority disables NavMeshAgent & ZombieNavigation cleanly.
            director.ConfigureAuthority(isHost: false);
            for (int i = 0; i < agents.Count; i++)
            {
                var navAgent = agents[i].GetComponent<NavMeshAgent>();
                var legacyNav = agents[i].GetComponent<ZombieNavigation>();
                var adapter = agents[i].GetComponent<ZombieRuntimeAdapter>();

                Assert.That(agents[i].IsHostAuthority, Is.False);
                Assert.That(adapter.IsHostAuthority, Is.False);
                Assert.That(navAgent.enabled, Is.False);
                Assert.That(adapter.NavMeshAgentEnabled, Is.False);
                Assert.That(legacyNav.enabled, Is.False);
            }

            // Remote client must not execute AI time-slice ticks.
            director.ManualStepForTest(0.20f, Vector3.zero, true);
            Assert.That(director.TotalTimeSliceTicksExecuted, Is.EqualTo(0));

            // Re-enable Host authority -> NavMeshAgent re-enables and 4 buckets tick evenly at 10Hz.
            director.ConfigureAuthority(isHost: true);
            for (int i = 0; i < agents.Count; i++)
            {
                Assert.That(agents[i].IsHostAuthority, Is.True);
                Assert.That(agents[i].GetComponent<NavMeshAgent>().enabled, Is.True);
                Assert.That(agents[i].GetComponent<ZombieNavigation>().enabled, Is.False);
            }

            for (int step = 0; step < 10; step++)
                director.ManualStepForTest(0.10f, Vector3.zero, true);

            Assert.That(director.TotalTimeSliceTicksExecuted, Is.EqualTo(40));
            for (int b = 0; b < CoopWaveSpawnDirector.BucketCount; b++)
                Assert.That(director.GetBucketTickCount(b), Is.EqualTo(10));
        }

        [UnityTest]
        public IEnumerator WP04_ExteriorBarricadeBreach_TearsAt1Point8SecondsPerPlank_AndVaultsToInterior()
        {
            var barricadeGo = Track(new GameObject("WP04_BarricadeWindow"));
            barricadeGo.transform.position = new Vector3(0f, 0f, 4f);

            var extPoint = new GameObject("ExteriorPoint").transform;
            extPoint.SetParent(barricadeGo.transform, false);
            extPoint.position = new Vector3(0f, 0f, 5.5f);

            var intrPoint = new GameObject("InteriorPoint").transform;
            intrPoint.SetParent(barricadeGo.transform, false);
            intrPoint.position = new Vector3(0f, 0f, 2.2f);

            var planks = new GameObject[BalanceCatalog.MaxBarricadePlanks];
            for (int i = 0; i < planks.Length; i++)
            {
                planks[i] = new GameObject($"Plank_{i + 1}");
                planks[i].transform.SetParent(barricadeGo.transform, false);
            }

            var barricade = barricadeGo.AddComponent<CoopBarricadeWindow>();
            barricade.Configure("win_wp04", "courtyard", extPoint, intrPoint, planks);

            CoopZombieMatchController match = CreateMatchController("WP04_Match");
            yield return null;

            // Leave 1 plank remaining so we can deterministically verify the 1.80s tear threshold and vault.
            for (int i = 0; i < BalanceCatalog.MaxBarricadePlanks - 1; i++)
                match.DamageBarricade(barricade.SocketId);
            barricade.SyncPlanks(match.GetBarricadePlanks(barricade.SocketId));
            Assert.That(match.GetBarricadePlanks(barricade.SocketId), Is.EqualTo(1));

            GameObject zombieGo = CreateHybridZombieObject("WP04_Breacher", extPoint.position, addLegacyNavigation: false, addNavMeshAgent: false);
            var agent = zombieGo.GetComponent<CoopZombieAgent>();
            ZombieArchetypeSpec spec = match.Catalog.Zombies[ZombieArchetype.Shambler];
            agent.Initialize(401, ZombieArchetype.Shambler, 150f, spec, match, barricade, match.transform, null);

            // Step 1.40s (past 1.35s, still < 1.80s): plank must NOT break early.
            for (int t = 0; t < 14; t++)
            {
                match.SpawnDirector.ManualStepForTest(0.10f, Vector3.zero, true);
                yield return null;
            }

            Assert.That(agent.LocomotionPhase, Is.EqualTo(CoopZombieLocomotionPhase.TearBarricade));
            Assert.That(agent.CurrentAnimState, Is.EqualTo(ZombieAnimState.TearBarricade));
            Assert.That(match.GetBarricadePlanks(barricade.SocketId), Is.EqualTo(1),
                "Plank must not tear before 1.80s elapsed.");

            // Step another 0.50s (total 1.90s >= 1.80s): final plank tears and vault begins.
            for (int t = 0; t < 5; t++)
            {
                match.SpawnDirector.ManualStepForTest(0.10f, Vector3.zero, true);
                yield return null;
            }

            Assert.That(match.GetBarricadePlanks(barricade.SocketId), Is.EqualTo(0));
            Assert.That(agent.LocomotionPhase, Is.EqualTo(CoopZombieLocomotionPhase.VaultWindow));

            // Allow smooth 0.65s window vault to complete in Update().
            float elapsed = 0f;
            while (agent.LocomotionPhase == CoopZombieLocomotionPhase.VaultWindow && elapsed < 1.5f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            Assert.That(agent.LocomotionPhase, Is.EqualTo(CoopZombieLocomotionPhase.ChaseTarget));
            Assert.That(Vector3.Distance(agent.transform.position, intrPoint.position), Is.LessThan(0.25f));
        }

        [UnityTest]
        public IEnumerator WP05_ZombieHealthDamageIntake_AwardsEscrowSpAndSalvage_WithZeroDoubleAward()
        {
            CoopZombieMatchController match = CreateMatchController("WP05_Match");
            yield return null;

            // Path A: CoopZombieAgent.ApplyDamage -> ZombieRuntimeAdapter -> ZombieHealth -> Match/Escrow
            GameObject shamblerGo = CreateHybridZombieObject("WP05_Shambler", new Vector3(0f, 0f, 5f), addLegacyNavigation: false, addNavMeshAgent: false);
            var shamblerAgent = shamblerGo.GetComponent<CoopZombieAgent>();
            shamblerAgent.Initialize(501, ZombieArchetype.Shambler, 50f, match.Catalog.Zombies[ZombieArchetype.Shambler], match, null, match.transform, null);

            int spStart = match.GetLocalLedger().SignalPoints;

            bool killedHit = shamblerAgent.ApplyDamage(20, HitZoneKind.Torso, isHeadshot: false, AmmoModType.None, attacker: null);
            Assert.That(killedHit, Is.False);
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spStart + BalanceCatalog.MeleeHitSpReward));

            bool killedHead = shamblerAgent.ApplyDamage(100, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, attacker: null);
            Assert.That(killedHead, Is.True);
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spStart + BalanceCatalog.MeleeHitSpReward + BalanceCatalog.HeadshotKillSpReward));

            // Path B: Direct ZombieHitRegion -> ZombieHealth -> ZombieRuntimeAdapter -> CoopZombieAgent -> Escrow (SP + Salvage)
            GameObject huskGo = CreateHybridZombieObject("WP05_SignalHusk", new Vector3(2f, 0f, 6f), addLegacyNavigation: false, addNavMeshAgent: false);
            var huskHealth = huskGo.GetComponent<ZombieHealth>();
            var huskAgent = huskGo.GetComponent<CoopZombieAgent>();

            var torsoGo = new GameObject("Hitbox_Torso");
            torsoGo.transform.SetParent(huskGo.transform, false);
            var torsoCol = torsoGo.AddComponent<CapsuleCollider>();
            torsoGo.AddComponent<CoopZombieHitbox>();
            var torsoRegion = torsoGo.AddComponent<ZombieHitRegion>();
            torsoRegion.Configure(huskHealth, DamageRegion.Body, 1.0f, torsoCol, ZombieBodyPart.Torso);

            var headGo = new GameObject("Hitbox_Head");
            headGo.transform.SetParent(huskGo.transform, false);
            var headCol = headGo.AddComponent<SphereCollider>();
            headGo.AddComponent<CoopZombieHitbox>();
            var headRegion = headGo.AddComponent<ZombieHitRegion>();
            headRegion.Configure(huskHealth, DamageRegion.Head, 2.0f, headCol, ZombieBodyPart.Head);

            ZombieArchetypeSpec huskSpec = match.Catalog.Zombies[ZombieArchetype.SignalHusk];
            huskAgent.Initialize(502, ZombieArchetype.SignalHusk, 100f, huskSpec, match, null, match.transform, null);
            yield return null;

            int spBeforeRegion = match.GetLocalLedger().SignalPoints;
            int salvageBeforeRegion = match.GetLocalLedger().Salvage;

            var bodyInfo = new DamageInfo
            {
                Amount = 30f,
                ShotId = 9001UL,
                HitCollider = torsoCol,
                Direction = Vector3.forward,
                SourcePosition = Vector3.zero,
                HitPoint = new Vector3(2f, 1f, 6f),
                HitNormal = Vector3.back,
                Category = DamageCategory.Bullet
            };
            DamageReceipt bodyReceipt = torsoRegion.ReceiveDamage(bodyInfo);
            Assert.That(bodyReceipt.AppliedDamage, Is.EqualTo(30f).Within(0.01f));
            Assert.That(huskAgent.CurrentHealth, Is.EqualTo(70f).Within(0.01f));
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBeforeRegion + BalanceCatalog.MeleeHitSpReward));

            var lethalHeadInfo = new DamageInfo
            {
                Amount = 100f,
                ShotId = 9002UL,
                HitCollider = headCol,
                Direction = Vector3.forward,
                SourcePosition = Vector3.zero,
                HitPoint = new Vector3(2f, 1.6f, 6f),
                HitNormal = Vector3.back,
                Category = DamageCategory.Bullet
            };
            DamageReceipt headReceipt = headRegion.ReceiveDamage(lethalHeadInfo);
            Assert.That(headReceipt.Terminal, Is.True);
            Assert.That(huskAgent.IsDead, Is.True);
            Assert.That(huskHealth.IsAlive, Is.False);
            Assert.That(
                match.GetLocalLedger().SignalPoints,
                Is.EqualTo(spBeforeRegion + BalanceCatalog.MeleeHitSpReward + BalanceCatalog.HeadshotKillSpReward),
                "Direct ZombieHitRegion kill must award exact SP with zero double-awarding.");
            Assert.That(
                match.GetLocalLedger().Salvage,
                Is.EqualTo(salvageBeforeRegion + huskSpec.SalvageDropAmount),
                "SignalHusk (100% SalvageDropChance) must grant exact Salvage through Escrow.");
        }

        [UnityTest]
        public IEnumerator WP06_TwentyFourActiveZombies_PathCleanlyOnRuntimeNavMesh_WithZeroConsoleExceptions()
        {
            var capturedErrors = new List<string>();
            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception)
                    capturedErrors.Add($"{type}: {condition}");
            }

            Application.logMessageReceived += OnLog;
            try
            {
                CreateRuntimeNavMeshArena(out _);

                var directorGo = Track(new GameObject("WP06_SpawnDirector"));
                var director = directorGo.AddComponent<CoopWaveSpawnDirector>();
                director.ConfigureAuthority(isHost: true);

                BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
                ZombieArchetypeSpec runnerSpec = catalog.Zombies[ZombieArchetype.Runner];

                var agents = new List<CoopZombieAgent>(24);
                var spawnPositions = new List<Vector3>(24);

                for (int i = 0; i < 24; i++)
                {
                    float x = -14f + (i % 8) * 4f;
                    float z = 10f + (i / 8) * 3.5f;
                    Vector3 spawnPos = new Vector3(x, 0f, z);
                    if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 3.0f, NavMesh.AllAreas))
                        spawnPos = hit.position;

                    GameObject zGo = CreateHybridZombieObject($"WP06_Zombie_{i + 1}", spawnPos);
                    var agent = zGo.GetComponent<CoopZombieAgent>();
                    agent.Initialize(i + 1, ZombieArchetype.Runner, 120f, runnerSpec, null, null, null, null);
                    director.RegisterAgent(agent);

                    agents.Add(agent);
                    spawnPositions.Add(zGo.transform.position);
                }

                yield return null;

                Vector3 targetPos = new Vector3(0f, 0f, -8f);
                for (int frame = 0; frame < 40; frame++)
                {
                    director.ManualStepForTest(0.10f, targetPos, true);
                    yield return new WaitForSeconds(0.03f);
                }

                for (int b = 0; b < CoopWaveSpawnDirector.BucketCount; b++)
                    Assert.That(director.GetBucketTickCount(b), Is.EqualTo(40));

                for (int i = 0; i < agents.Count; i++)
                {
                    var navAgent = agents[i].GetComponent<NavMeshAgent>();
                    Assert.That(navAgent.enabled, Is.True);
                    Assert.That(navAgent.isOnNavMesh, Is.True);

                    float moved = Vector3.Distance(agents[i].transform.position, spawnPositions[i]);
                    Assert.That(moved, Is.GreaterThan(0.15f), $"Zombie {i + 1} failed to path along runtime NavMesh.");
                }

                Assert.That(capturedErrors, Is.Empty,
                    $"24 active zombies on NavMesh must produce zero Console errors/exceptions: {string.Join(" | ", capturedErrors)}");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }
    }
}
