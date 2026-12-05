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
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopZombieFairHordePlayModeTests
    {
        private static int _sceneSeq;
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        private readonly List<NavMeshSurface> _surfaces = new List<NavMeshSurface>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            NavMesh.RemoveAllNavMeshData();
            Scene isolated = SceneManager.CreateScene($"S016_FairHorde_Isolated_{++_sceneSeq}");
            SceneManager.SetActiveScene(isolated);

            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene candidate = SceneManager.GetSceneAt(i);
                if (candidate.IsValid() &&
                    candidate != isolated &&
                    candidate.isLoaded &&
                    !candidate.name.StartsWith("InitTestScene", StringComparison.Ordinal))
                {
                    AsyncOperation unload = SceneManager.UnloadSceneAsync(candidate);
                    for (int frames = 0; frames < 30 && unload != null && !unload.isDone; frames++)
                        yield return null;
                }
            }

            NavMesh.RemoveAllNavMeshData();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            CoopSeveredLimbPool.Instance?.ClearAllLimbs();

            for (int i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i] != null)
                    _surfaces[i].RemoveData();
            }
            _surfaces.Clear();
            NavMesh.RemoveAllNavMeshData();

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

        private GameObject CreateNavMeshFloor(string name = "S016TestNavFloor")
        {
            var envRoot = Track(new GameObject(name));
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "NavFloor";
            floor.transform.SetParent(envRoot.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(80f, 1f, 80f);

            Physics.SyncTransforms();

            var surface = envRoot.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            _surfaces.Add(surface);

            return envRoot;
        }

        private CoopZombieMatchController CreateMatchWithPlayer(
            string name,
            out CoopPlayerController player)
        {
            var matchGo = Track(new GameObject(name + "_Match"));
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = Track(new GameObject(name + "_Player"));
            playerGo.transform.position = Vector3.zero;
            playerGo.AddComponent<CharacterController>();

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var cam = camGo.AddComponent<Camera>();

            var flashGo = new GameObject("PlayerFlashlight");
            flashGo.transform.SetParent(camGo.transform, false);
            flashGo.transform.localPosition = Vector3.zero;
            var flashlight = flashGo.AddComponent<Light>();
            flashlight.type = LightType.Spot;
            flashlight.enabled = true;

            player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, flashlight, null);
            playerGo.AddComponent<WeaponRuntimeAdapter>();

            match.ConfigureSceneReferences(null, Array.Empty<Light>(), null, player);
            return match;
        }

        private CoopZombieSpawnPoint CreateSpawnPoint(string name, string zoneId, Vector3 position)
        {
            var go = Track(new GameObject(name));
            go.transform.position = position;
            var sp = go.AddComponent<CoopZombieSpawnPoint>();
            sp.Configure(zoneId, null);
            return sp;
        }

        private CoopZombieAgent SpawnArchetypeAgent(
            string name,
            Vector3 position,
            int entityId,
            ZombieArchetype archetype,
            float maxHp,
            CoopZombieMatchController match,
            Transform targetPlayer,
            bool addNavMeshAgent = false)
        {
            var go = Track(new GameObject(name));
            go.transform.position = position;

            if (addNavMeshAgent)
            {
                var nav = go.AddComponent<NavMeshAgent>();
                nav.radius = 0.35f;
                nav.height = 1.8f;
                nav.stoppingDistance = 1.45f;
                nav.autoRepath = false;
            }

            go.AddComponent<ZombieHealth>();
            go.AddComponent<ZombieDismemberment>();
            var agent = go.AddComponent<CoopZombieAgent>();
            go.AddComponent<ZombieRuntimeAdapter>();
            go.AddComponent<CoopDismembermentBridge>();
            go.AddComponent<CoopArchetypeBehaviors>();
            if (archetype == ZombieArchetype.Stalker)
                go.AddComponent<CoopAuditoryMemoryBridge>();
            if (archetype == ZombieArchetype.SignalHusk)
                go.AddComponent<CoopSignalHuskBossController>();

            ZombieArchetypeSpec spec = match.Catalog.Zombies[archetype];
            agent.Initialize(entityId, archetype, maxHp, spec, match, null, targetPlayer, null);
            return agent;
        }

        [UnityTest]
        public IEnumerator WP01_TwentyZombieSurround_Enforces025sAttackToken_MaxEightHitsInTwoSeconds()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP01", out CoopPlayerController player);
            yield return null;

            player.SetArmor(100f);
            player.RegenerateHealth(player.MaxHealth);

            const int packSize = 20;
            var pack = new CoopZombieAgent[packSize];
            for (int i = 0; i < packSize; i++)
            {
                float angleRad = (i / (float)packSize) * Mathf.PI * 2f;
                Vector3 pos = new Vector3(Mathf.Cos(angleRad) * 1.25f, 0f, Mathf.Sin(angleRad) * 1.25f);
                pack[i] = SpawnArchetypeAgent(
                    $"WP01_Shambler_{i}",
                    pos,
                    100 + i,
                    ZombieArchetype.Shambler,
                    150f,
                    match,
                    player.transform,
                    addNavMeshAgent: false);
            }

            float windowStart = Time.time;
            while (Time.time - windowStart < 1.98f)
            {
                player.SetArmor(100f);
                player.RegenerateHealth(player.MaxHealth);
                yield return null;
            }

            int totalMeleeHits = 0;
            int totalDenied = 0;
            for (int i = 0; i < packSize; i++)
            {
                totalMeleeHits += pack[i].MeleeHitsLandedCount;
                totalDenied += pack[i].AttackTokensDeniedCount;
            }

            Assert.That(totalMeleeHits, Is.GreaterThanOrEqualTo(1).And.LessThanOrEqualTo(8),
                $"0.25s AttackTokenArbitrator must cap 20 surrounding Shamblers to <= 8 hits in 2.0s window (actual: {totalMeleeHits}).");
            Assert.That(totalDenied, Is.GreaterThan(0),
                "20 surrounding Shamblers must incur attack token denials.");
            Assert.That(match.AttackTokenArbitrator.DeniedCount, Is.GreaterThan(0));
            Assert.That(match.Escrow.GetPlayer(match.LocalPlayerId).IsDowned, Is.False);
        }

        [UnityTest]
        public IEnumerator WP01B_SignalHuskChargeAndShockwave_Respect025sAttackToken_NoSameFrameBurst()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP01B", out CoopPlayerController player);
            yield return null;

            player.SetArmor(0f);
            player.RegenerateHealth(player.MaxHealth);

            CoopZombieAgent boss = SpawnArchetypeAgent(
                "WP01B_SignalHusk",
                new Vector3(0f, 0f, 1.8f),
                200,
                ZombieArchetype.SignalHusk,
                850f,
                match,
                player.transform,
                addNavMeshAgent: false);
            var bossCtrl = boss.GetComponent<CoopSignalHuskBossController>();
            Assert.That(bossCtrl, Is.Not.Null);
            yield return null;

            // Keep slot 0 attack token continuously occupied while SignalHusk winds up and fires Shockwave (0.50s)
            match.AttackTokenArbitrator.Reset();
            player.RegenerateHealth(player.MaxHealth);
            float hpBefore = player.CurrentHealth;

            float elapsed = 0f;
            while (bossCtrl.ShockwaveCount == 0 && elapsed < 1.5f)
            {
                match.TryAcquireZombieAttackToken(0, Time.time);
                yield return null;
                elapsed += Time.deltaTime;
            }

            Assert.That(bossCtrl.ShockwaveCount, Is.GreaterThanOrEqualTo(1),
                "SignalHusk within 4.5m must trigger its Ground Shockwave.");
            Assert.That(match.AttackTokenArbitrator.DeniedCount, Is.GreaterThanOrEqualTo(1),
                "SignalHusk Ground Shockwave must consult 0.25s AttackTokenArbitrator and be denied while token is occupied.");
            Assert.That(player.CurrentHealth, Is.EqualTo(hpBefore).Within(0.01f),
                "Denied attack token must prevent SignalHusk Shockwave burst damage on player.");
        }

        [UnityTest]
        public IEnumerator WP02_StrandedZombieMonitor_2sInterval_RequeuesOver45mAndStuck12sWithExactHpPreserved()
        {
            CreateSpawnPoint("WP02_SP_NE", "courtyard", new Vector3(12f, 0f, 12f));
            CreateSpawnPoint("WP02_SP_NW", "courtyard", new Vector3(-12f, 0f, 12f));
            CreateSpawnPoint("WP02_SP_SE", "courtyard", new Vector3(12f, 0f, -12f));
            CreateSpawnPoint("WP02_SP_SW", "courtyard", new Vector3(-12f, 0f, -12f));

            CoopZombieMatchController match = CreateMatchWithPlayer("WP02", out CoopPlayerController player);
            yield return null;

            match.WaveDirector.BeginNextWave();
            Assert.That(match.WaveDirector.TrySpawnNext(out int farId, out QueuedZombieEntry farEntry), Is.True);
            Assert.That(match.WaveDirector.TrySpawnNext(out int stuckId, out QueuedZombieEntry stuckEntry), Is.True);
            Assert.That(match.WaveDirector.TrySpawnNext(out int heldCrawlerId, out _), Is.True);

            while (match.WaveDirector.TrySpawnNext(out int extraId, out _))
                Assert.That(match.WaveDirector.RegisterZombieKilled(extraId, out _), Is.True);

            Assert.That(match.WaveDirector.PendingInQueue, Is.EqualTo(0));
            Assert.That(match.WaveDirector.ActiveCount, Is.EqualTo(3));
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Active));

            var blockingWall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            blockingWall.name = "WP02_BlockingWall";
            blockingWall.transform.position = new Vector3(0f, 1.5f, 11f);
            blockingWall.transform.localScale = new Vector3(24f, 3f, 1f);
            Physics.SyncTransforms();

            // Real leg-severed Crawler > 45m away
            CoopZombieAgent farCrawler = SpawnArchetypeAgent(
                "WP02_FarCrawler",
                new Vector3(0f, 0f, 52f),
                farId,
                farEntry.Archetype,
                150f,
                match,
                player.transform);

            bool farKilled = farCrawler.ApplyDamage(75, HitZoneKind.LeftLeg, isHeadshot: false, AmmoModType.None, player);
            Assert.That(farKilled, Is.False);
            Assert.That(farCrawler.IsCrawler, Is.True, "Leg hit >= 45% must convert far Shambler into a Crawler.");
            byte expectedMask = farCrawler.DismemberMask;
            float expectedHp = farCrawler.CurrentHealth;
            Assert.That(expectedMask, Is.Not.EqualTo((byte)0));
            Assert.That(expectedHp, Is.EqualTo(75f).Within(0.01f));

            CoopZombieAgent stuckRunner = SpawnArchetypeAgent(
                "WP02_StuckRunner",
                new Vector3(0f, 0f, 12f),
                stuckId,
                ZombieArchetype.Runner,
                120f,
                match,
                player.transform);
            Assert.That(stuckRunner, Is.Not.Null);

            // Second Crawler kept within 45m and advancing normally (must stay alive, never requeued)
            CoopZombieAgent activeNearCrawler = SpawnArchetypeAgent(
                "WP02_NearCrawler",
                new Vector3(0f, 0f, 20f),
                heldCrawlerId,
                ZombieArchetype.Shambler,
                150f,
                match,
                player.transform);
            Assert.That(activeNearCrawler.ApplyDamage(75, HitZoneKind.LeftLeg, isHeadshot: false, AmmoModType.None, player), Is.False);
            Assert.That(activeNearCrawler.IsCrawler, Is.True);

            int limbsBeforeRespawn = CoopSeveredLimbPool.Instance != null ? CoopSeveredLimbPool.Instance.ActiveLimbCount : 0;

            // Step 2.0s once -> >45m Crawler requeues immediately while preserving HP + Crawler + DismemberMask
            match.SpawnDirector.ManualStepStrandedMonitorForTest(2.0f, player.transform.position, true, match);
            Assert.That(match.SpawnDirector.StrandedRequeueCount, Is.EqualTo(1));
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Active),
                "Requeuing stranded zombie with empty queue must NEVER trigger Intermission.");

            // Step 2.0s five more times (total 12.0s), moving activeNearCrawler >= 0.45m each 2s so it stays alive
            for (int i = 0; i < 5; i++)
            {
                activeNearCrawler.transform.position += new Vector3(0.5f, 0f, 0f);
                match.SpawnDirector.ManualStepStrandedMonitorForTest(2.0f, player.transform.position, true, match);
            }

            Assert.That(match.SpawnDirector.StrandedRequeueCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(activeNearCrawler.IsDead, Is.False);
            Assert.That(ContainsAgent(match.SpawnDirector.ActiveAgents, activeNearCrawler), Is.True,
                "Crawler moving normally within 45m must remain alive and never be requeued.");
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Active),
                "Requeuing stranded zombies must keep match in Active phase rather than Intermission.");

            // Allow MatchController.Update -> TickSpawning to respawn both requeued entities
            float waitElapsed = 0f;
            while (match.WaveDirector.PendingInQueue > 0 && waitElapsed < 5.0f)
            {
                waitElapsed += 0.1f;
                yield return new WaitForSeconds(0.1f);
            }

            Assert.That(match.WaveDirector.PendingInQueue, Is.EqualTo(0));
            Assert.That(match.SpawnDirector.ActiveZombieCount, Is.EqualTo(3));

            CoopZombieAgent respawnedFar = null;
            for (int i = 0; i < match.SpawnDirector.ActiveAgents.Count; i++)
            {
                CoopZombieAgent candidate = match.SpawnDirector.ActiveAgents[i];
                if (candidate != null && candidate.EntityId == farId)
                {
                    respawnedFar = candidate;
                    break;
                }
            }

            Assert.That(respawnedFar, Is.Not.Null, "Respawned stranded zombie must retain its EntityId.");
            Assert.That(respawnedFar.CurrentHealth, Is.EqualTo(expectedHp).Within(0.01f),
                "Respawned stranded zombie must retain exact preserved HP (75 HP).");
            Assert.That(respawnedFar.MaxHealth, Is.EqualTo(farEntry.OriginalMaxHealth).Within(0.01f),
                "Respawned stranded zombie must preserve OriginalMaxHealth instead of shrinking MaxHealth to remaining HP.");
            Assert.That(respawnedFar.IsCrawler, Is.True,
                "Respawned stranded Crawler must preserve IsCrawler == true.");
            Assert.That(respawnedFar.DismemberMask, Is.EqualTo(expectedMask),
                "Respawned stranded Crawler must preserve exact DismemberMask.");
            Assert.That(respawnedFar.EffectiveMoveSpeedMeters, Is.EqualTo(BalanceCatalog.CrawlerMoveSpeedMps).Within(0.001f),
                "Respawned stranded Crawler must keep 0.85 m/s crawl speed.");

            int limbsAfterRespawn = CoopSeveredLimbPool.Instance != null ? CoopSeveredLimbPool.Instance.ActiveLimbCount : 0;
            Assert.That(limbsAfterRespawn, Is.EqualTo(limbsBeforeRespawn),
                "Silent dismember restoration on respawn must NOT spawn duplicate severed limb chunks at the window.");
        }

        [UnityTest]
        public IEnumerator WP03_SpawnNodeSelector_100Waves360CameraSpin_ZeroSpawnsWithin8mOr18mFrustum()
        {
            var playerGo = Track(new GameObject("WP03_Player"));
            playerGo.transform.position = Vector3.zero;
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            var cam = camGo.AddComponent<Camera>();

            // Solid wall occluding the South 14m spawn node
            var occlusionWall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            occlusionWall.name = "WP03_OcclusionWall";
            occlusionWall.transform.position = new Vector3(0f, 1.5f, -7.0f);
            occlusionWall.transform.localScale = new Vector3(6f, 4f, 1f);
            Physics.SyncTransforms();
            yield return null;

            CoopZombieSpawnPoint nearNorth = CreateSpawnPoint("WP03_NearN", "courtyard", new Vector3(0f, 0f, 5f));
            CoopZombieSpawnPoint nearEast = CreateSpawnPoint("WP03_NearE", "courtyard", new Vector3(5f, 0f, 0f));
            CoopZombieSpawnPoint lockedNorth = CreateSpawnPoint("WP03_LockedN", "north_yard", new Vector3(0f, 0f, -25f));
            CoopZombieSpawnPoint midNorth = CreateSpawnPoint("WP03_MidN", "courtyard", new Vector3(0f, 0f, 14f));
            CoopZombieSpawnPoint midWest = CreateSpawnPoint("WP03_MidW", "courtyard", new Vector3(-14f, 0f, 0f));
            CoopZombieSpawnPoint midEast = CreateSpawnPoint("WP03_MidE", "courtyard", new Vector3(14f, 0f, 0f));
            CoopZombieSpawnPoint occludedSouth = CreateSpawnPoint("WP03_OccludedS", "courtyard", new Vector3(0f, 0f, -14f));
            CoopZombieSpawnPoint farNE = CreateSpawnPoint("WP03_FarNE", "courtyard", new Vector3(20f, 0f, 20f));
            CoopZombieSpawnPoint farSW = CreateSpawnPoint("WP03_FarSW", "courtyard", new Vector3(-20f, 0f, -20f));

            var nodes = new[] { nearNorth, nearEast, lockedNorth, midNorth, midWest, midEast, occludedSouth, farNE, farSW };
            var selector = new CoopSpawnNodeSelector();
            selector.ConfigureNodes(nodes);

            int unlockedZonesMask = SpawnNodeFilterDomain.GetZoneBitMask(new ZoneId("courtyard"));
            float yaw = 0f;

            for (int wave = 0; wave < 100; wave++)
            {
                cam.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                Vector3 fwd = cam.transform.forward;
                var frustum = new PlayerViewFrustum(new Vec3(0f, 0f, 0f), new Vec3(fwd.x, fwd.y, fwd.z));

                CoopZombieSpawnPoint selected = SelectWithSingleFrustum(selector, unlockedZonesMask, in frustum, out bool usedFallback);

                Assert.That(selected, Is.Not.Null);
                Assert.That(usedFallback, Is.False);
                Assert.That(selected, Is.Not.SameAs(nearNorth));
                Assert.That(selected, Is.Not.SameAs(nearEast));
                Assert.That(selected, Is.Not.SameAs(lockedNorth), "Locked zone node must never be selected.");

                Vector3 pos = selected.transform.position;
                float dist = Vector3.Distance(pos, Vector3.zero);
                Assert.That(dist, Is.GreaterThan(BalanceCatalog.SpawnMinDistanceMeters),
                    $"Iteration {wave}: selected spawn within <= 8m ({dist:F2}m).");

                if (!ReferenceEquals(selected, occludedSouth) && dist <= BalanceCatalog.SpawnFrustumGuardRangeMeters)
                {
                    bool insideFrustum = SpawnNodeFilterDomain.IsInsideForwardFrustum(new Vec3(pos.x, pos.y, pos.z), in frustum);
                    Assert.That(insideFrustum, Is.False,
                        $"Iteration {wave}: selected unoccluded node {selected.name} inside 18m 70-deg forward frustum at yaw {yaw:F1}.");
                }

                yaw = (yaw + 13.7f) % 360f;
            }

            Assert.That(selector.TotalSelections, Is.EqualTo(100));
            Assert.That(selector.FallbackSelections, Is.EqualTo(0));

            // Prove occludedSouth IS selected when facing South (yaw == 180) and only occludedSouth is candidate
            var southOnlySelector = new CoopSpawnNodeSelector();
            southOnlySelector.ConfigureNodes(new[] { occludedSouth });
            var facingSouth = new PlayerViewFrustum(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, -1f));
            Transform southSelectedTr = InvokeSelectValidNodeContract(southOnlySelector, unlockedZonesMask, in facingSouth);
            Assert.That(southSelectedTr, Is.SameAs(occludedSouth.transform),
                "Occluded node behind solid wall inside 18m frustum must be permitted via SelectValidNode.");
            Assert.That(southOnlySelector.FallbackSelections, Is.EqualTo(0));

            // Regression test for Ash Creek 2.40m WinLintel bug: ray at eyeY = 1.60m (feetY = 0.05m) passes cleanly under 2.40m lintel
            var lintelWall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            lintelWall.name = "WP03_WinLintel";
            lintelWall.transform.position = new Vector3(0f, 2.75f, 7.0f); // bottom at y = 2.40m
            lintelWall.transform.localScale = new Vector3(4f, 0.7f, 0.5f);
            Physics.SyncTransforms();

            var lintelSelector = new CoopSpawnNodeSelector();
            lintelSelector.ConfigureNodes(new[] { midNorth });
            var eyeFrustum = new PlayerViewFrustum(new Vec3(0f, 1.60f - 1.55f, 0f), new Vec3(0f, 0f, 1f));
            Transform lintelFallbackCheck = InvokeSelectValidNodeContract(lintelSelector, unlockedZonesMask, in eyeFrustum);
            Assert.That(lintelFallbackCheck, Is.SameAs(midNorth.transform));
            Assert.That(lintelSelector.FallbackSelections, Is.EqualTo(1),
                "Open window below 2.40m WinLintel must have unobstructed LOS and block midNorth (triggering fallback on single-node set).");
        }

        private static Transform InvokeSelectValidNodeContract(
            CoopSpawnNodeSelector selector,
            int unlockedZonesMask,
            in PlayerViewFrustum frustum)
        {
            Span<PlayerViewFrustum> frustums = stackalloc PlayerViewFrustum[1];
            frustums[0] = frustum;
            return selector.SelectValidNode(unlockedZonesMask, frustums);
        }

        private static bool ContainsAgent(IReadOnlyList<CoopZombieAgent> agents, CoopZombieAgent target)
        {
            if (agents == null || target == null)
                return false;
            for (int i = 0; i < agents.Count; i++)
            {
                if (ReferenceEquals(agents[i], target))
                    return true;
            }
            return false;
        }

        private static CoopZombieSpawnPoint SelectWithSingleFrustum(
            CoopSpawnNodeSelector selector,
            int unlockedZonesMask,
            in PlayerViewFrustum frustum,
            out bool usedFallback)
        {
            Span<PlayerViewFrustum> frustums = stackalloc PlayerViewFrustum[1];
            frustums[0] = frustum;
            return selector.SelectValidSpawnPoint(unlockedZonesMask, frustums, out usedFallback);
        }

        [UnityTest]
        public IEnumerator WP04_LastThreeSprint_AcceleratesStandingShamblersTo36Mps_WhileCrawlerStays085Mps()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP04", out CoopPlayerController player);
            yield return null;

            match.WaveDirector.BeginNextWave();
            Assert.That(match.WaveDirector.TrySpawnNext(out int id1, out _), Is.True);
            Assert.That(match.WaveDirector.TrySpawnNext(out int id2, out _), Is.True);
            Assert.That(match.WaveDirector.TrySpawnNext(out int id3, out _), Is.True);

            while (match.WaveDirector.TrySpawnNext(out int extraId, out _))
                Assert.That(match.WaveDirector.RegisterZombieKilled(extraId, out _), Is.True);

            Assert.That(match.WaveDirector.PendingInQueue, Is.EqualTo(0));
            Assert.That(match.WaveDirector.RemainingTotal, Is.EqualTo(3));
            Assert.That(match.IsLastThreeSprintActive, Is.True);

            CoopZombieAgent standingA = SpawnArchetypeAgent(
                "WP04_StandingA", new Vector3(-2f, 0f, 12f), id1, ZombieArchetype.Shambler, 100f, match, player.transform);
            CoopZombieAgent bossHusk = SpawnArchetypeAgent(
                "WP04_SignalHusk", new Vector3(0f, 0f, 12f), id2, ZombieArchetype.SignalHusk, 500f, match, player.transform);
            CoopZombieAgent crawler = SpawnArchetypeAgent(
                "WP04_Crawler", new Vector3(2f, 0f, 12f), id3, ZombieArchetype.Shambler, 100f, match, player.transform);

            bool killed = crawler.ApplyDamage(50, HitZoneKind.LeftLeg, isHeadshot: false, AmmoModType.None, player);
            Assert.That(killed, Is.False);
            yield return null;

            Assert.That(match.IsLastThreeSprintActive, Is.True);
            Assert.That(standingA.EffectiveMoveSpeedMeters, Is.GreaterThanOrEqualTo(BalanceCatalog.LastThreeSprintSpeedMps));
            Assert.That(bossHusk.EffectiveMoveSpeedMeters, Is.EqualTo(3.5f).Within(0.01f),
                "SignalHusk Boss must remain exempt from 3.6 m/s Last-Three Sprint.");
            Assert.That(crawler.IsCrawler, Is.True);
            Assert.That(crawler.EffectiveMoveSpeedMeters, Is.EqualTo(BalanceCatalog.CrawlerMoveSpeedMps).Within(0.001f));

            // CryoSlow must halve Last-Three sprinter (3.6 -> 1.8 m/s) instead of being overridden
            Assert.That(standingA.ApplyDamage(10, HitZoneKind.Torso, isHeadshot: false, AmmoModType.CryoSlow, player), Is.False);
            Assert.That(standingA.EffectiveMoveSpeedMeters, Is.EqualTo(BalanceCatalog.LastThreeSprintSpeedMps * 0.5f).Within(0.01f),
                "CryoSlow must halve Last-Three Sprint speed rather than being clamped back to 3.6 m/s.");
        }

        [UnityTest]
        public IEnumerator WP05_NoiseDecoyThrowable_GameplayNoiseSystemBridge_Diverts10Shamblers_IgnoresSignalHusk_AndDetonates120Dmg()
        {
            CreateNavMeshFloor("WP05_Floor");
            CoopZombieMatchController match = CreateMatchWithPlayer("WP05", out CoopPlayerController player);
            var noiseBridge = match.gameObject.AddComponent<CoopGameplayNoiseBridge>();
            match.SetGameplayNoiseBridge(noiseBridge);

            // Wire Overclock Bench + Power Grid to verify real in-world [T] tertiary crafting
            var benchGo = Track(new GameObject("WP05_OverclockBench"));
            var bench = benchGo.AddComponent<CoopOverclockBench>();
            yield return null;

            for (int k = 0; k < 4; k++)
                match.Escrow.AwardCombatAction(new CommandId(1, 9500 + k), match.LocalPlayerId, CombatRewardType.RelayQuestStep, doubleSignalActive: false);
            Assert.That(match.TryActivatePower(), Is.True);
            match.Escrow.GrantSalvage(match.LocalPlayerId, 150);
            Assert.That(match.GetLocalLedger().Salvage, Is.EqualTo(150));

            Assert.That(bench.GetTertiaryPrompt(match, player), Does.Contain("[T] Craft Noise Decoy"));
            Assert.That(bench.TryTertiaryInteract(match, player), Is.True);
            Assert.That(match.GetLocalLedger().Salvage, Is.EqualTo(75));
            Assert.That(match.GetLocalLedger().NoiseDecoyCharges, Is.EqualTo(1));

            Assert.That(bench.TryTertiaryInteract(match, player), Is.True);
            Assert.That(match.GetLocalLedger().Salvage, Is.EqualTo(0));
            Assert.That(match.GetLocalLedger().NoiseDecoyCharges, Is.EqualTo(2));
            Assert.That(bench.GetTertiaryPrompt(match, player), Is.EqualTo("Noise Decoy FULL [2/2]"));

            // Solid wall occluding a Shambler inside 5.5m radius (must block detonation damage)
            var wallGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wallGo.name = "WP05_BlastOcclusionWall";
            wallGo.transform.position = new Vector3(-5.0f, 1.5f, 6.0f);
            wallGo.transform.localScale = new Vector3(0.6f, 3.0f, 4.0f);
            Physics.SyncTransforms();

            Vector3 decoyTarget = new Vector3(-8f, 0f, 6f);
            var shamblers = new CoopZombieAgent[10];
            for (int i = 0; i < shamblers.Length; i++)
            {
                float angle = (i / (float)shamblers.Length) * Mathf.PI * 2f;
                Vector3 pos = decoyTarget + new Vector3(Mathf.Cos(angle) * 2.4f, 0f, Mathf.Sin(angle) * 2.4f);
                // Keep all 10 unoccluded on the west side of wallGo (-5.0f)
                if (pos.x > -5.5f) pos.x = -5.8f;
                shamblers[i] = SpawnArchetypeAgent(
                    $"WP05_Shambler_{i}",
                    pos,
                    500 + i,
                    ZombieArchetype.Shambler,
                    200f,
                    match,
                    player.transform,
                    addNavMeshAgent: true);
            }

            CoopZombieAgent occludedShambler = SpawnArchetypeAgent(
                "WP05_OccludedShambler",
                new Vector3(-3.8f, 0f, 6.0f), // 4.2m from decoyTarget, behind solid wall at x=-5.0
                590,
                ZombieArchetype.Shambler,
                200f,
                match,
                player.transform,
                addNavMeshAgent: false);

            CoopZombieAgent signalHusk = SpawnArchetypeAgent(
                "WP05_SignalHusk",
                new Vector3(-8f, 0f, 14f), // 8.0m away (outside 5.5m blast, inside 18m lure — Boss immune)
                599,
                ZombieArchetype.SignalHusk,
                500f,
                match,
                player.transform,
                addNavMeshAgent: true);
            yield return null;

            bool thrown = match.TryThrowNoiseDecoy(
                player,
                new Vector3(-8f, 0.5f, 6f),
                new Vector3(0f, -10f, 0f),
                out CoopNoiseDecoyThrowable decoy);
            Assert.That(thrown, Is.True);
            Assert.That(decoy, Is.Not.Null);
            Track(decoy.gameObject);

            for (int i = 0; i < 6 && !decoy.HasLanded; i++)
                decoy.StepForTest(0.05f);

            Assert.That(decoy.HasLanded, Is.True);
            Assert.That(decoy.HasNavMeshLurePoint, Is.True);
            Assert.That(Vector3.Distance(decoy.LurePosition, decoyTarget), Is.LessThan(1.0f));
            Assert.That(noiseBridge.AcceptedEventCount, Is.GreaterThanOrEqualTo(1UL));
            Assert.That(noiseBridge.RegisteredListenerCount, Is.EqualTo(12));
            Assert.That(noiseBridge.TryGetLastNoiseEvent(shamblers[0], out var heardEv), Is.True,
                "GameplayNoiseBridge must deliver emitted Noise Decoy event to registered Shambler listener.");
            Assert.That(heardEv.BaseRadiusMeters, Is.EqualTo(BalanceCatalog.NoiseDecoyRadiusMeters).Within(0.1f));

            for (int bucket = 0; bucket < CoopWaveSpawnDirector.BucketCount; bucket++)
                match.SpawnDirector.ManualStepForTest(CoopWaveSpawnDirector.BucketSliceIntervalSeconds, player.transform.position, true);

            for (int i = 0; i < shamblers.Length; i++)
            {
                Assert.That(shamblers[i].IsFollowingDecoy, Is.True,
                    $"Shambler {i} inside 18m decoy radius must follow Noise Decoy.");
                Assert.That(shamblers[i].LocomotionPhase, Is.EqualTo(CoopZombieLocomotionPhase.InvestigateDecoy));
            }

            Assert.That(signalHusk.IsFollowingDecoy, Is.False,
                "SignalHusk Boss must remain strictly immune to Noise Decoy lure.");
            Assert.That(signalHusk.LocomotionPhase, Is.Not.EqualTo(CoopZombieLocomotionPhase.InvestigateDecoy));

            bool sawAcceleratedBeepPhase = false;
            for (int step = 0; step < 65 && !decoy.HasDetonated; step++)
            {
                decoy.StepForTest(0.10f);
                if (!decoy.HasDetonated &&
                    decoy.RemainingSeconds <= BalanceCatalog.NoiseDecoyAccelerateBeepFinalSeconds &&
                    decoy.DomainState.IsAcceleratedBeepPhase)
                {
                    sawAcceleratedBeepPhase = true;
                }
            }

            Assert.That(sawAcceleratedBeepPhase, Is.True,
                "Noise Decoy must enter accelerated beep phase in final 1.5s.");
            Assert.That(decoy.BeepCount, Is.GreaterThanOrEqualTo(8),
                "6.0s decoy with final 1.5s accelerated cadence must emit >= 8 beeps.");
            Assert.That(decoy.HasDetonated, Is.True);
            Assert.That(decoy.LastDetonationDamageCount, Is.EqualTo(10),
                "Only the 10 unoccluded Shamblers within 5.5m should take detonation damage.");

            for (int i = 0; i < shamblers.Length; i++)
            {
                Assert.That(shamblers[i].CurrentHealth,
                    Is.EqualTo(200f - BalanceCatalog.NoiseDecoyDetonationDamage).Within(0.5f),
                    $"Shambler {i} inside 5.5m radius must take 120 detonation damage.");
            }

            Assert.That(occludedShambler.CurrentHealth, Is.EqualTo(200f).Within(0.01f),
                "Solid wall must occlude Noise Decoy detonation damage.");
            Assert.That(signalHusk.CurrentHealth, Is.EqualTo(500f).Within(0.01f),
                "SignalHusk outside 5.5m blast radius must take 0 detonation damage.");
            Assert.That(player.LastHitTier, Is.Not.EqualTo(HitFeedbackTier.None),
                "Noise Decoy detonation hits must drive player hitmarker feedback.");

            // Post-detonation: surviving Shamblers must return cleanly to ChaseTarget
            for (int bucket = 0; bucket < CoopWaveSpawnDirector.BucketCount; bucket++)
                match.SpawnDirector.ManualStepForTest(CoopWaveSpawnDirector.BucketSliceIntervalSeconds, player.transform.position, true);

            for (int i = 0; i < shamblers.Length; i++)
            {
                Assert.That(shamblers[i].IsFollowingDecoy, Is.False);
                Assert.That(shamblers[i].LocomotionPhase, Is.EqualTo(CoopZombieLocomotionPhase.ChaseTarget));
            }
        }

        [UnityTest]
        public IEnumerator WP05B_NoiseDecoy_OffNavMeshClampAndUnreachableFallback_DoesNotStrandOrLureZombies()
        {
            CreateNavMeshFloor("WP05B_Floor"); // 80x80m -> edge at x=40, z=40
            CoopZombieMatchController match = CreateMatchWithPlayer("WP05B", out CoopPlayerController player);
            var noiseBridge = match.gameObject.AddComponent<CoopGameplayNoiseBridge>();
            match.SetGameplayNoiseBridge(noiseBridge);
            yield return null;

            match.Escrow.GrantNoiseDecoyCharges(match.LocalPlayerId, 2);

            CoopZombieAgent shambler = SpawnArchetypeAgent(
                "WP05B_Shambler",
                new Vector3(36f, 0f, 0f),
                701,
                ZombieArchetype.Shambler,
                200f,
                match,
                player.transform,
                addNavMeshAgent: true);

            // Case 1: Thrown 1.8m outside NavMesh (<= 3.0m) -> clamps cleanly onto NavMesh edge and lures
            Assert.That(match.TryThrowNoiseDecoy(player, new Vector3(41.8f, 0f, 0f), Vector3.zero, out CoopNoiseDecoyThrowable clampedDecoy), Is.True);
            Track(clampedDecoy.gameObject);
            Assert.That(clampedDecoy.HasLanded, Is.True);
            Assert.That(clampedDecoy.HasNavMeshLurePoint, Is.True);
            Assert.That(clampedDecoy.LurePosition.x, Is.LessThanOrEqualTo(40.1f));
            Assert.That(match.SpawnDirector.TryGetNearestActiveDecoy(shambler.transform.position, ZombieArchetype.Shambler, out _), Is.True);
            clampedDecoy.ForceCancelAndRecycle();

            // Case 2: Thrown 15m outside NavMesh (> 3.0m) -> unreachable! Must NOT lure or strand zombies, still detonates
            Assert.That(match.TryThrowNoiseDecoy(player, new Vector3(55.0f, 0f, 0f), Vector3.zero, out CoopNoiseDecoyThrowable offBoundsDecoy), Is.True);
            Track(offBoundsDecoy.gameObject);
            Assert.That(offBoundsDecoy.HasLanded, Is.True);
            Assert.That(offBoundsDecoy.HasNavMeshLurePoint, Is.False);
            Assert.That(match.SpawnDirector.TryGetNearestActiveDecoy(shambler.transform.position, ZombieArchetype.Shambler, out _), Is.False,
                "Off-NavMesh unreachable decoy (> 3.0m) must NEVER lure zombies into unreachable geometry.");

            for (int step = 0; step < 65 && !offBoundsDecoy.HasDetonated; step++)
                offBoundsDecoy.StepForTest(0.10f);
            Assert.That(offBoundsDecoy.HasDetonated, Is.True, "Unreachable decoy must still tick and detonate cleanly.");
        }

        [UnityTest]
        public IEnumerator WP06_FairHordeSystems_SteadyStateZeroGcAndZeroConsoleExceptions()
        {
            CreateNavMeshFloor("WP06_Floor");
            var capturedErrors = new List<string>();

            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception)
                    capturedErrors.Add($"{type}: {condition}");
            }

            Application.logMessageReceived += OnLog;
            try
            {
                CreateSpawnPoint("WP06_SP_NE", "courtyard", new Vector3(14f, 0f, 14f));
                CreateSpawnPoint("WP06_SP_NW", "courtyard", new Vector3(-14f, 0f, 14f));
                CreateSpawnPoint("WP06_SP_SE", "courtyard", new Vector3(14f, 0f, -14f));
                CreateSpawnPoint("WP06_SP_SW", "courtyard", new Vector3(-14f, 0f, -14f));

                CoopZombieMatchController match = CreateMatchWithPlayer("WP06", out CoopPlayerController player);
                var noiseBridge = match.gameObject.AddComponent<CoopGameplayNoiseBridge>();
                match.SetGameplayNoiseBridge(noiseBridge);
                yield return null;

                ZombieArchetype[] testArchetypes =
                {
                    ZombieArchetype.Shambler,
                    ZombieArchetype.Runner,
                    ZombieArchetype.Stalker,
                    ZombieArchetype.SignalHusk
                };

                var agents = new CoopZombieAgent[testArchetypes.Length];
                for (int i = 0; i < testArchetypes.Length; i++)
                {
                    agents[i] = SpawnArchetypeAgent(
                        $"WP06_{testArchetypes[i]}",
                        new Vector3(4f + i * 0.8f, 0f, 11f),
                        600 + i,
                        testArchetypes[i],
                        250f,
                        match,
                        player.transform,
                        addNavMeshAgent: false);
                }
                yield return null;

                int unlockedMask = SpawnNodeFilterDomain.GetZoneBitMask(new ZoneId("courtyard"));
                Vector3 playerPos = player.transform.position;
                Vector3 decoyPos = new Vector3(5f, 0f, 10f);
                var frustum = new PlayerViewFrustum(
                    new Vec3(playerPos.x, playerPos.y, playerPos.z),
                    new Vec3(0f, 0f, 1f));

                match.Escrow.GrantNoiseDecoyCharges(match.LocalPlayerId, 1);
                Assert.That(match.TryThrowNoiseDecoy(player, decoyPos, Vector3.zero, out CoopNoiseDecoyThrowable activeDecoy), Is.True);
                Track(activeDecoy.gameObject);

                // Warmup before GC measurement
                for (int w = 0; w < 8; w++)
                {
                    SelectWithSingleFrustum(match.SpawnNodeSelector, unlockedMask, in frustum, out _);
                    match.AttackTokenArbitrator.TryAcquireAttackToken(0, 1.0f + w * 0.30f);
                    match.SpawnDirector.ManualStepForTest(0.025f, playerPos, true);
                    match.SpawnDirector.ManualStepStrandedMonitorForTest(0.25f, playerPos, true, match);
                    noiseBridge.EmitDecoyNoise(1UL, decoyPos, 18f, 0.85f, 5.0f);
                    activeDecoy.StepForTest(0.016f);
                }

                long gcBefore = GC.GetAllocatedBytesForCurrentThread();
                for (int step = 0; step < 20; step++)
                {
                    SelectWithSingleFrustum(match.SpawnNodeSelector, unlockedMask, in frustum, out _);
                    match.AttackTokenArbitrator.TryAcquireAttackToken(0, 10.0f + step * 0.30f);
                    match.SpawnDirector.ManualStepForTest(0.025f, playerPos, true);
                    match.SpawnDirector.ManualStepStrandedMonitorForTest(0.25f, playerPos, true, match);
                    noiseBridge.EmitDecoyNoise(1UL, decoyPos, 18f, 0.85f, 5.0f);
                    activeDecoy.StepForTest(0.016f);
                }
                long gcAfter = GC.GetAllocatedBytesForCurrentThread();

                Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                    "S016 steady-state Fair Horde systems (SpawnNodeSelector, AttackTokenArbitrator, TimeSliced AI, StrandedMonitor, NoiseBridge) must allocate 0 bytes.");

                yield return null;
                Assert.That(capturedErrors, Is.Empty,
                    "Expected 0 Console errors/exceptions across S016 steady-state Fair Horde execution.");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }
    }
}
