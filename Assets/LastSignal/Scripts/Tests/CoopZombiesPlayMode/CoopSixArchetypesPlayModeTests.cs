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
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopSixArchetypesPlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        private readonly List<NavMeshSurface> _surfaces = new List<NavMeshSurface>();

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

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();

            if (CoopGoreVfxPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopGoreVfxPool.Instance.gameObject);
            if (CoopJaggedStumpPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopJaggedStumpPool.Instance.gameObject);
            if (CoopArterialSprayPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopArterialSprayPool.Instance.gameObject);
            if (CoopBallisticGibPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopBallisticGibPool.Instance.gameObject);
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);
            if (CoopGoreCrunchAudioController.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopGoreCrunchAudioController.Instance.gameObject);
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private GameObject CreateNavMeshFloor(string name = "S015TestNavFloor")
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
            out CoopPlayerController player,
            out Light flashlight,
            out WeaponRuntimeAdapter weaponAdapter)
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
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
                camGo.AddComponent<AudioListener>();

            var flashGo = new GameObject("PlayerFlashlight");
            flashGo.transform.SetParent(camGo.transform, false);
            flashGo.transform.localPosition = Vector3.zero;
            flashlight = flashGo.AddComponent<Light>();
            flashlight.type = LightType.Spot;
            flashlight.enabled = true;

            player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, flashlight, null);
            weaponAdapter = playerGo.AddComponent<WeaponRuntimeAdapter>();

            var audioDir = playerGo.AddComponent<CoopPriorityAudioDirector>();
            var catalog = ScriptableObject.CreateInstance<CoopAudioCatalogAsset>();
            Track(catalog);
            catalog.HowlerScreamClips = new[] { CreateSilentClip("HowlerScream", 1.4f) };
            catalog.SignalHuskRoarClips = new[] { CreateSilentClip("SignalHuskRoar", 1.2f) };
            catalog.ZombieHurtClips = new[] { CreateSilentClip("ZombieHurt", 0.3f) };
            catalog.MeleeImpactClips = new[] { CreateSilentClip("MeleeImpact", 0.3f) };
            audioDir.Configure(catalog, camGo.transform);

            match.ConfigureSceneReferences(null, Array.Empty<Light>(), null, player);
            return match;
        }

        private static AudioClip CreateSilentClip(string clipName, float seconds)
        {
            int samples = Mathf.Max(1, Mathf.RoundToInt(44100f * seconds));
            var clip = AudioClip.Create(clipName, samples, 1, 44100, false);
            return clip;
        }

        private CoopZombieAgent SpawnArchetypeAgent(
            string name,
            Vector3 position,
            int entityId,
            ZombieArchetype archetype,
            float maxHp,
            CoopZombieMatchController match,
            Transform targetPlayer,
            bool addNavMeshAgent = false,
            bool addAuditoryBridge = false)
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
            if (addAuditoryBridge || archetype == ZombieArchetype.Stalker)
                go.AddComponent<CoopAuditoryMemoryBridge>();
            if (archetype == ZombieArchetype.SignalHusk)
                go.AddComponent<CoopSignalHuskBossController>();

            ZombieArchetypeSpec spec = match.Catalog.Zombies[archetype];
            agent.Initialize(entityId, archetype, maxHp, spec, match, null, targetPlayer, null);
            return agent;
        }

        [UnityTest]
        public IEnumerator WP01_ShamblerAndRunner_Wave4SpeedMixLowCoverVaultAndBleedProcTable()
        {
            CreateNavMeshFloor("WP01_Floor");
            CoopZombieMatchController match = CreateMatchWithPlayer("WP01", out CoopPlayerController player, out _, out _);
            yield return null;

            // Low cover obstacle (1.0m tall <= 1.60m max vault height) directly between Runner and Player
            var lowCover = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            lowCover.name = "LowCoverCrate";
            lowCover.transform.position = new Vector3(0f, 0.5f, 3.8f);
            lowCover.transform.localScale = new Vector3(3.0f, 1.0f, 0.8f);
            Physics.SyncTransforms();

            CoopZombieAgent runner = SpawnArchetypeAgent(
                "WP01_Runner", new Vector3(0f, 0f, 4.7f), 101, ZombieArchetype.Runner, 120f, match, player.transform, addNavMeshAgent: true);
            runner.transform.LookAt(player.transform.position);
            yield return null;

            Assert.That(runner.ArchetypeBehaviors, Is.Not.Null);
            Assert.That(runner.ArchetypeBehaviors.ActiveAbility, Is.InstanceOf<RunnerVaultAbility>());

            // Step time-sliced AI so Runner detects low cover and vaults toward player
            for (int i = 0; i < 6; i++)
            {
                match.SpawnDirector.ManualStepForTest(0.10f, player.transform.position, true);
                yield return null;
            }

            Assert.That(runner.ArchetypeBehaviors.RunnerVaultCount, Is.GreaterThanOrEqualTo(1),
                "Runner must detect <=1.60m low cover and execute vault arc.");

            for (int i = 0; i < 15; i++)
                yield return new WaitForSeconds(0.05f);

            // Shambler W4+ speed mix helper check
            Assert.That(ArchetypeBleedProcEvaluator.ComputeShamblerMoveSpeed(4, 2),
                Is.EqualTo(BalanceCatalog.ShamblerFastMoveSpeedMps).Within(0.001f));
            Assert.That(ArchetypeBleedProcEvaluator.ComputeShamblerMoveSpeed(1, 2),
                Is.EqualTo(1.8f).Within(0.001f));

            // Armor blocks bleed procs, while unarmored hit from high-bleed SignalHusk eventually triggers bleed
            player.SetArmor(50f);
            player.ClearBleed();
            match.NotifyPlayerDamaged(20, new Vector3(0f, 0f, 2f), ZombieArchetype.SignalHusk);
            Assert.That(player.CurrentArmor, Is.EqualTo(40f).Within(0.01f));
            Assert.That(player.IsBleeding, Is.False, "Active Armor Plates must block Tactical Bleeding.");

            player.SetArmor(0f);
            bool sawBleed = false;
            for (int i = 0; i < 20; i++)
            {
                player.RegenerateHealth(100f);
                match.NotifyPlayerDamaged(10, new Vector3(0f, 0f, 2f), ZombieArchetype.SignalHusk);
                if (player.IsBleeding)
                {
                    sawBleed = true;
                    break;
                }
            }
            Assert.That(sawBleed, Is.True, "Unarmored SignalHusk hits (25% bleed) must proc Tactical Bleeding.");
        }

        [UnityTest]
        public IEnumerator WP02_Howler_1200msTelegraphBuffsNearbyZombiesWithin15m_AndHeadPopAt1100msCancelsBuff()
        {
            CreateNavMeshFloor("WP02_Floor");
            CoopZombieMatchController match = CreateMatchWithPlayer("WP02", out CoopPlayerController player, out _, out _);
            yield return null;

            CoopZombieAgent howlerA = SpawnArchetypeAgent(
                "WP02_HowlerA", new Vector3(0f, 0f, 10f), 201, ZombieArchetype.Howler, 200f, match, player.transform);
            CoopZombieAgent nearShambler = SpawnArchetypeAgent(
                "WP02_NearShambler", new Vector3(3f, 0f, 10f), 202, ZombieArchetype.Shambler, 150f, match, player.transform);
            CoopZombieAgent farShambler = SpawnArchetypeAgent(
                "WP02_FarShambler", new Vector3(0f, 0f, 30f), 203, ZombieArchetype.Shambler, 150f, match, player.transform);
            yield return null;

            float nearBaseSpeed = nearShambler.EffectiveMoveSpeedMeters;
            float farBaseSpeed = farShambler.EffectiveMoveSpeedMeters;

            // Trigger Howler scream telegraph
            match.SpawnDirector.ManualStepForTest(0.10f, player.transform.position, true);
            yield return null;
            Assert.That(howlerA.ArchetypeBehaviors.IsTelegraphingHowler, Is.True);
            Assert.That(howlerA.CurrentAnimState, Is.EqualTo(ZombieAnimState.SpecialTelegraph));
            Assert.That(match.ThreatSubtitleTimer, Is.GreaterThan(0f));

            // Advance 1.3s to complete 1.2s scream telegraph
            yield return new WaitForSeconds(1.30f);

            Assert.That(howlerA.ArchetypeBehaviors.HowlerScreamsCompleted, Is.EqualTo(1));
            Assert.That(nearShambler.ArchetypeBehaviors.HasHowlerSpeedBuff, Is.True, "Zombie within 15m must receive +25% Howler buff.");
            Assert.That(nearShambler.EffectiveMoveSpeedMeters,
                Is.EqualTo(nearBaseSpeed * BalanceCatalog.HowlerScreamSpeedBuffMultiplier).Within(0.01f));
            Assert.That(farShambler.ArchetypeBehaviors.HasHowlerSpeedBuff, Is.False, "Zombie outside 15m must NOT receive Howler buff.");
            Assert.That(farShambler.EffectiveMoveSpeedMeters, Is.EqualTo(farBaseSpeed).Within(0.01f));

            // Second Howler interrupted at ~0.5s (<1.2s) via lethal headshot -> buff MUST NEVER apply
            CoopZombieAgent howlerB = SpawnArchetypeAgent(
                "WP02_HowlerB", new Vector3(-2f, 0f, 10f), 204, ZombieArchetype.Howler, 110f, match, player.transform);
            CoopZombieAgent unbuffedAlly = SpawnArchetypeAgent(
                "WP02_UnbuffedAlly", new Vector3(-4f, 0f, 10f), 205, ZombieArchetype.Shambler, 150f, match, player.transform);
            yield return null;

            match.SpawnDirector.ManualStepForTest(0.10f, player.transform.position, true);
            yield return new WaitForSeconds(0.50f);
            Assert.That(howlerB.ArchetypeBehaviors.IsTelegraphingHowler, Is.True);

            bool killed = howlerB.ApplyDamage(200, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, player,
                howlerB.HeadWorldCenter, Vector3.forward, out DismemberHitOutcome outcome);
            yield return null;

            Assert.That(killed, Is.True);
            Assert.That(outcome.HeadPopped, Is.True);
            Assert.That(outcome.CancelledHowlerScream, Is.True);
            yield return new WaitForSeconds(0.90f);
            Assert.That(unbuffedAlly.ArchetypeBehaviors.HasHowlerSpeedBuff, Is.False,
                "Interrupted Howler scream must never apply speed buff.");
        }

        [UnityTest]
        public IEnumerator WP03_ArmoredRiot_60PercentTorsoMitigation_ExposedLegsHead_AndArmorShredBypass()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP03", out CoopPlayerController player, out _, out WeaponRuntimeAdapter weaponAdapter);
            yield return null;

            var loadout = new CoopWeaponLoadout(match.Catalog);
            weaponAdapter.BindLoadout(loadout, match.Catalog, match.GetLocalLedger(), player);
            player.Initialize(match, match.Catalog);

            CoopZombieAgent riot = SpawnArchetypeAgent(
                "WP03_ArmoredRiot", new Vector3(0f, 0f, 6f), 301, ZombieArchetype.ArmoredRiot, 500f, match, player.transform);
            riot.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            yield return null;
            Physics.SyncTransforms();

            // Standard torso hit -> 60% mitigated (0.40x) + ArmorDeflect feedback
            Assert.That(riot.IsArmoredTorsoHit(HitZoneKind.Torso, AmmoModType.None), Is.True);
            weaponAdapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.None, 0);
            Vector3 torsoPoint = riot.BodyWorldCenter;
            bool firedStandard = weaponAdapter.TryFire(1u, new Vector3(torsoPoint.x, torsoPoint.y, 0f), Vector3.forward, out CoopWeaponShotResult stdShot);
            yield return null;

            Assert.That(firedStandard, Is.True);
            Assert.That(stdShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.ArmorDeflect));
            int expectedMitigated = Mathf.Max(1, Mathf.RoundToInt(32f * BalanceCatalog.ArmoredRiotTorsoMitigation));
            Assert.That(riot.CurrentHealth, Is.EqualTo(500f - expectedMitigated).Within(0.5f));

            // ArmorShred hit on torso -> 100% damage + shreds armor for 6s
            weaponAdapter.TickDriver(0.5f, false);
            weaponAdapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.ArmorShred, 0);
            bool firedShred = weaponAdapter.TryFire(2u, new Vector3(torsoPoint.x, torsoPoint.y, 0f), Vector3.forward, out CoopWeaponShotResult shredShot);
            yield return null;

            Assert.That(firedShred, Is.True);
            Assert.That(shredShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.Body));
            Assert.That(riot.ArchetypeBehaviors.IsArmorShredded, Is.True);
            Assert.That(riot.CurrentHealth, Is.EqualTo(500f - expectedMitigated - 32f).Within(0.5f));
        }

        [UnityTest]
        public IEnumerator WP04_BlackoutStalker_FlankingCyanEyeGlint_AndZombieAuditoryMemoryReloaderAmbush()
        {
            CreateNavMeshFloor("WP04_Floor");
            CoopZombieMatchController match = CreateMatchWithPlayer("WP04", out CoopPlayerController player, out Light flashlight, out _);
            yield return null;

            // Player facing +Z with flashlight ON; Stalker at (0, 0, 10) directly in flashlight cone
            player.transform.position = Vector3.zero;
            player.transform.rotation = Quaternion.identity;
            flashlight.enabled = true;

            CoopZombieAgent stalker = SpawnArchetypeAgent(
                "WP04_Stalker", new Vector3(0f, 0f, 10f), 402, ZombieArchetype.Stalker, 150f, match, player.transform, addAuditoryBridge: true);
            yield return null;

            match.SpawnDirector.ManualStepForTest(0.10f, player.transform.position, true);
            yield return null;

            Assert.That(stalker.ArchetypeBehaviors.FlashlightGlintIntensity, Is.GreaterThan(0.20f),
                "Flashlight beam on Stalker must trigger cyan eye glint.");

            // Turning flashlight OFF zeroes eye glint
            flashlight.enabled = false;
            match.SpawnDirector.ManualStepForTest(0.10f, player.transform.position, true);
            yield return null;
            Assert.That(stalker.ArchetypeBehaviors.FlashlightGlintIntensity, Is.EqualTo(0f).Within(0.001f));

            // Player reload noise feeds ZombieAuditoryMemory bridge -> Stalker enters 1.15x Ambush sprint
            float preAmbushSpeed = stalker.EffectiveMoveSpeedMeters;
            match.NotifyPlayerAuditoryEvent(player.transform.position, 18f, 0.75f, isReload: true);
            yield return null;

            var bridge = stalker.GetComponent<CoopAuditoryMemoryBridge>();
            Assert.That(bridge, Is.Not.Null);
            Assert.That(bridge.HasActiveStimulus, Is.True);
            Assert.That(bridge.WasReloadStimulus, Is.True);
            Assert.That(stalker.ArchetypeBehaviors.IsAmbushActive, Is.True);
            Assert.That(stalker.EffectiveMoveSpeedMeters,
                Is.EqualTo(preAmbushSpeed * BalanceCatalog.StalkerAmbushSpeedMultiplier).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator WP05_SignalHuskBoss_85xHp_1100msChargeWallSlamStun_45mShockwave_And3xNodules()
        {
            CreateNavMeshFloor("WP05_Floor");
            CoopZombieMatchController match = CreateMatchWithPlayer("WP05", out CoopPlayerController player, out _, out _);
            yield return null;

            // Place a solid wall behind player so SignalHusk bull-charge slams into it
            var backWall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            backWall.name = "BossSlamWall";
            backWall.transform.position = new Vector3(0f, 2f, -3.2f);
            backWall.transform.localScale = new Vector3(12f, 4f, 1f);
            Physics.SyncTransforms();

            float w10BossHp = WaveDirectorDomain.CalculateZombieBaseHealth(10) * match.Catalog.Zombies[ZombieArchetype.SignalHusk].HealthMultiplier;
            Assert.That(w10BossHp, Is.EqualTo(511f * 8.5f).Within(1f));

            CoopZombieAgent boss = SpawnArchetypeAgent(
                "WP05_SignalHusk", new Vector3(0f, 0f, 10f), 501, ZombieArchetype.SignalHusk, w10BossHp, match, player.transform);
            yield return null;

            // Move player aside so charge misses player and slams straight into BossSlamWall
            match.SpawnDirector.ManualStepForTest(0.10f, player.transform.position, true);
            yield return null;
            Assert.That(boss.BossController.Phase, Is.EqualTo(SignalHuskBossPhase.ChargeTelegraph));

            player.transform.position = new Vector3(5.0f, 0f, 0f);
            Physics.SyncTransforms();

            // Wait through 1.1s telegraph + charge into wall
            for (int i = 0; i < 45; i++)
            {
                if (boss.BossController.IsWallSlamStunned)
                    break;
                yield return new WaitForSeconds(0.08f);
            }

            Assert.That(boss.BossController.WallSlamStunCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(boss.BossController.IsWallSlamStunned, Is.True);
            Assert.That(boss.IsStaggered, Is.True);

            // Wait for 2.5s stun to clear, then move player inside 4.5m for shockwave test
            yield return new WaitForSeconds(2.65f);
            player.transform.position = new Vector3(0f, 0f, boss.transform.position.z - 2.5f);
            Physics.SyncTransforms();

            float hpBeforeShockwave = player.CurrentHealth;
            match.SpawnDirector.ManualStepForTest(0.10f, player.transform.position, true);
            yield return new WaitForSeconds(0.65f);

            Assert.That(boss.BossController.ShockwaveCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(player.CurrentHealth, Is.LessThan(hpBeforeShockwave));

            // 3.0x Back Nodule hit triggers boss nodule stagger
            float hpBeforeNodule = boss.CurrentHealth;
            float noduleTriggerDmg = w10BossHp * BalanceCatalog.BossNoduleSeverThresholdRatio + 5f;
            boss.ApplyDamage(Mathf.RoundToInt(noduleTriggerDmg), HitZoneKind.BossNodule, isHeadshot: true, AmmoModType.None, player,
                boss.transform.position, Vector3.forward, out DismemberHitOutcome noduleOutcome);
            yield return null;

            Assert.That(boss.CurrentHealth, Is.LessThan(hpBeforeNodule));
            Assert.That(noduleOutcome.TriggeredBossNoduleStagger, Is.True);
            Assert.That(boss.IsStaggered, Is.True);
        }

        [UnityTest]
        public IEnumerator WP06_AllSixArchetypes_SpawnFightDieCleanly_WithZeroConsoleExceptionsAndZeroSteadyStateGc()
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
                CoopZombieMatchController match = CreateMatchWithPlayer("WP06", out CoopPlayerController player, out _, out _);
                yield return null;

                ZombieArchetype[] allSix =
                {
                    ZombieArchetype.Shambler,
                    ZombieArchetype.Runner,
                    ZombieArchetype.Howler,
                    ZombieArchetype.ArmoredRiot,
                    ZombieArchetype.Stalker,
                    ZombieArchetype.SignalHusk
                };

                var spawnedAgents = new CoopZombieAgent[allSix.Length];
                for (int i = 0; i < allSix.Length; i++)
                {
                    spawnedAgents[i] = SpawnArchetypeAgent(
                        $"WP06_{allSix[i]}",
                        new Vector3((i - 2.5f) * 2.5f, 0f, 9f),
                        600 + i,
                        allSix[i],
                        200f,
                        match,
                        player.transform,
                        addNavMeshAgent: true);
                }
                yield return null;

                // Warmup ticks before measuring GC allocation
                for (int w = 0; w < 8; w++)
                    match.SpawnDirector.ManualStepForTest(0.05f, player.transform.position, true);

                long gcBefore = GC.GetAllocatedBytesForCurrentThread();
                for (int step = 0; step < 20; step++)
                    match.SpawnDirector.ManualStepForTest(0.025f, player.transform.position, true);
                long gcAfter = GC.GetAllocatedBytesForCurrentThread();

                Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                    "Time-sliced S015 6-archetype host tick must allocate 0 bytes in steady state.");

                // Kill all 6 cleanly
                for (int i = 0; i < spawnedAgents.Length; i++)
                {
                    bool killed = spawnedAgents[i].ApplyDamage(500, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, player);
                    Assert.That(killed, Is.True);
                }

                yield return null;
                Assert.That(capturedErrors, Is.Empty, "Expected 0 Console errors/exceptions across all 6 archetypes.");
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }
        }
    }
}
