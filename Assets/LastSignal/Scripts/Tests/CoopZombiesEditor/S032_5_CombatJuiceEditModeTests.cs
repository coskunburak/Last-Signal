using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class S032_5_CombatJuiceEditModeTests
    {
        private readonly List<GameObject> _created = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoopZombieDeathCollapseDriver.ClearActiveCorpseRegistryForTests();
            CoopGoreSettings.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            CoopZombieDeathCollapseDriver.ClearActiveCorpseRegistryForTests();
            CoopGoreSettings.ResetForTests();
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private GameObject Track(GameObject go)
        {
            if (go != null)
                _created.Add(go);
            return go;
        }

        private CoopZombieAgent CreateAgent(string name, int entityId, ZombieArchetype archetype = ZombieArchetype.Shambler, float maxHp = 50f)
        {
            var go = Track(new GameObject(name));
            var agent = go.AddComponent<CoopZombieAgent>();
            agent.Initialize(
                entityId: entityId,
                archetype: archetype,
                maxHp: maxHp,
                spec: null,
                match: null,
                barricade: null,
                targetPlayer: null,
                catalog: null);
            return agent;
        }

        [Test]
        public void Stage1_Frame0KillRegistersWaveDirectorAndDisablesHitboxesImmediately()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var waveDirector = new WaveDirectorDomain(catalog, playerCount: 1);
            waveDirector.StartMatch();
            waveDirector.BeginNextWave();

            int initialRemaining = waveDirector.RemainingTotal;
            Assert.IsTrue(waveDirector.TrySpawnNext(out int entityId, out QueuedZombieEntry entry));
            Assert.AreEqual(1, waveDirector.ActiveCount);

            CoopZombieAgent agent = CreateAgent("Zombie_Frame0Kill", entityId, entry.Archetype, maxHp: 50f);
            Collider[] collidersBefore = agent.GetComponentsInChildren<Collider>(true);
            Assert.Greater(collidersBefore.Length, 0, "Expected zombie hitboxes to be created on Initialize.");
            for (int i = 0; i < collidersBefore.Length; i++)
                Assert.IsTrue(collidersBefore[i].enabled, "Expected hitbox colliders enabled before kill.");

            bool killed = agent.ApplyDamage(
                amount: 200,
                hitZone: HitZoneKind.Torso,
                isHeadshot: false,
                ammoMod: AmmoModType.None,
                attacker: null,
                hitPoint: agent.BodyWorldCenter,
                hitDirection: Vector3.forward,
                out _);

            Assert.IsTrue(killed);
            Assert.IsTrue(agent.IsDead);
            Assert.AreEqual(CoopZombieLocomotionPhase.Dead, agent.LocomotionPhase);
            Assert.IsNotNull(agent.DeathCollapseDriver);
            Assert.IsTrue(agent.DeathCollapseDriver.IsCollapsing);
            Assert.AreEqual(CorpseCollapsePhase.KnockbackCollapse, agent.DeathCollapseDriver.Phase);
            Assert.IsTrue(agent.gameObject.activeSelf, "Corpse must remain active on frame 0 instead of vanishing.");

            Collider[] collidersAfter = agent.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < collidersAfter.Length; i++)
                Assert.IsFalse(collidersAfter[i].enabled, "All hitbox colliders must disable immediately on frame 0.");

            Assert.IsTrue(waveDirector.RegisterZombieKilled(agent.EntityId, out _));
            Assert.AreEqual(0, waveDirector.ActiveCount);
            Assert.AreEqual(initialRemaining - 1, waveDirector.RemainingTotal);
        }

        [Test]
        public void Stage1_WallClampPreventsWallClippingAndScalesByWeaponAndArchetype()
        {
            Assert.AreEqual(0.40f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_m9_9mm", false, ZombieArchetype.Shambler), 0.001f);
            Assert.AreEqual(0.45f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_compact_45", false, ZombieArchetype.Shambler), 0.001f);
            Assert.AreEqual(0.55f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_ar556_carbine", false, ZombieArchetype.Shambler), 0.001f);
            Assert.AreEqual(0.75f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_mk14_scout", false, ZombieArchetype.Shambler), 0.001f);
            Assert.AreEqual(0.85f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_arc_disruptor", false, ZombieArchetype.Shambler), 0.001f);
            Assert.AreEqual(0.95f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_357_revolver", false, ZombieArchetype.Shambler), 0.001f);
            Assert.AreEqual(1.05f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance(BalanceCatalog.QuickMeleeWeaponId, true, ZombieArchetype.Shambler), 0.001f);
            Assert.AreEqual(1.45f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_m870_pump", false, ZombieArchetype.Shambler), 0.001f);

            Assert.AreEqual(1.45f * 1.10f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_m870_pump", false, ZombieArchetype.Howler), 0.001f);
            Assert.AreEqual(1.45f * 0.55f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_m870_pump", false, ZombieArchetype.ArmoredRiot), 0.001f);
            Assert.AreEqual(1.45f * 0.35f, CoopZombieDeathCollapseDriver.ComputeTargetSlideDistance("wpn_m870_pump", false, ZombieArchetype.SignalHusk), 0.001f);

            GameObject wallGo = Track(new GameObject("TestWall"));
            wallGo.layer = 0;
            wallGo.transform.position = new Vector3(0f, 1f, 1.10f);
            var wallCollider = wallGo.AddComponent<BoxCollider>();
            wallCollider.size = new Vector3(4f, 3f, 1f); // Front face at z = 0.60f
            Physics.SyncTransforms();

            CoopZombieAgent clampedZombie = CreateAgent("Zombie_WallClamped", entityId: 101);
            clampedZombie.transform.position = Vector3.zero;
            clampedZombie.DeathCollapseDriver.EnvironmentLayerMaskOverride = 1 << 0;
            clampedZombie.DeathCollapseDriver.BeginDeathCollapse(
                agent: clampedZombie,
                poolManager: null,
                hitDirectionWorld: Vector3.forward,
                weaponId: "wpn_m870_pump",
                isMelee: false,
                archetype: ZombieArchetype.Shambler,
                wasHeadPopped: false,
                entityId: 101);

            for (int i = 0; i < 14; i++)
                clampedZombie.DeathCollapseDriver.AdvanceCollapse(0.02f);

            Assert.IsTrue(clampedZombie.DeathCollapseDriver.WasWallClamped);
            Assert.LessOrEqual(clampedZombie.DeathCollapseDriver.ClampedSlideDistanceMeters, 0.30f);
            Assert.LessOrEqual(clampedZombie.transform.position.z, 0.30f);

            Object.DestroyImmediate(wallGo);
            Physics.SyncTransforms();

            CoopZombieAgent openZombie = CreateAgent("Zombie_OpenSpace", entityId: 102);
            openZombie.transform.position = Vector3.zero;
            openZombie.DeathCollapseDriver.EnvironmentLayerMaskOverride = 1 << 0;
            openZombie.DeathCollapseDriver.BeginDeathCollapse(
                agent: openZombie,
                poolManager: null,
                hitDirectionWorld: Vector3.forward,
                weaponId: "wpn_m870_pump",
                isMelee: false,
                archetype: ZombieArchetype.Shambler,
                wasHeadPopped: false,
                entityId: 102);

            for (int i = 0; i < 14; i++)
                openZombie.DeathCollapseDriver.AdvanceCollapse(0.02f);

            Assert.IsFalse(openZombie.DeathCollapseDriver.WasWallClamped);
            Assert.AreEqual(1.45f, openZombie.transform.position.z, 0.05f);
            float tiltAngle = Quaternion.Angle(Quaternion.identity, openZombie.transform.rotation);
            Assert.GreaterOrEqual(tiltAngle, 75f);
        }

        [Test]
        public void Stage1_FifoCorpseCapEvictsOldestBeyond16()
        {
            var poolGo = Track(new GameObject("ZombiePoolManager"));
            var poolManager = poolGo.AddComponent<CoopZombiePoolManager>();
            poolManager.Prewarm();

            var agents = new CoopZombieAgent[20];
            for (int i = 0; i < agents.Length; i++)
            {
                agents[i] = CreateAgent("Zombie_Fifo_" + i, entityId: 200 + i);
                agents[i].transform.position = new Vector3(i * 2f, 0f, 0f);
                agents[i].DeathCollapseDriver.BeginDeathCollapse(
                    agent: agents[i],
                    poolManager: poolManager,
                    hitDirectionWorld: Vector3.forward,
                    weaponId: "wpn_m9_9mm",
                    isMelee: false,
                    archetype: ZombieArchetype.Shambler,
                    wasHeadPopped: false,
                    entityId: 200 + i);
            }

            Assert.AreEqual(CoopZombieDeathCollapseDriver.MaxLingeringCorpses, CoopZombieDeathCollapseDriver.ActiveCorpseCount);
            Assert.AreEqual(4, poolManager.PooledHostAgentCount);

            for (int i = 0; i < 4; i++)
            {
                Assert.IsFalse(agents[i].gameObject.activeSelf, "Oldest corpses should be recycled cleanly.");
                Assert.AreEqual(CorpseCollapsePhase.Inactive, agents[i].DeathCollapseDriver.Phase);
            }

            for (int i = 4; i < agents.Length; i++)
            {
                Assert.IsTrue(agents[i].gameObject.activeSelf);
                Assert.IsTrue(agents[i].DeathCollapseDriver.IsCollapsing);
            }
        }

        [Test]
        public void Stage1_PhaseBSinkAndResetForPoolRestoresCleanState()
        {
            var poolGo = Track(new GameObject("ZombiePoolManager_Reset"));
            var poolManager = poolGo.AddComponent<CoopZombiePoolManager>();
            poolManager.Prewarm();

            CoopZombieAgent agent = CreateAgent("Zombie_PoolReset", entityId: 301, ZombieArchetype.Shambler, maxHp: 50f);
            bool killed = agent.ApplyDamage(
                amount: 200,
                hitZone: HitZoneKind.Head,
                isHeadshot: true,
                ammoMod: AmmoModType.None,
                attacker: null,
                hitPoint: agent.HeadWorldCenter,
                hitDirection: Vector3.forward,
                out DismemberHitOutcome outcome);

            Assert.IsTrue(killed);
            Assert.IsTrue(outcome.HeadPopped);
            Assert.AreNotEqual(0, agent.DismemberMask);

            agent.DeathCollapseDriver.ResetStateOnly();
            agent.DeathCollapseDriver.BeginDeathCollapse(
                agent: agent,
                poolManager: poolManager,
                hitDirectionWorld: Vector3.forward,
                weaponId: "wpn_m870_pump",
                isMelee: false,
                archetype: ZombieArchetype.Shambler,
                wasHeadPopped: true,
                entityId: 301);

            agent.DeathCollapseDriver.AdvanceCollapse(1.00f);
            Assert.AreEqual(CorpseCollapsePhase.GroundLinger, agent.DeathCollapseDriver.Phase);
            Assert.IsTrue(agent.gameObject.activeSelf);
            Assert.AreEqual(0f, agent.transform.position.y, 0.01f);

            agent.DeathCollapseDriver.AdvanceCollapse(1.55f); // total 2.55s -> GroundSink
            Assert.AreEqual(CorpseCollapsePhase.GroundSink, agent.DeathCollapseDriver.Phase);
            Assert.Less(agent.transform.position.y, -0.25f);

            agent.DeathCollapseDriver.AdvanceCollapse(0.30f); // total 2.85s -> Recycle
            Assert.AreEqual(1, poolManager.PooledHostAgentCount);
            Assert.AreEqual(0, CoopZombieDeathCollapseDriver.ActiveCorpseCount);
            Assert.IsFalse(agent.gameObject.activeSelf);
            Assert.IsFalse(agent.IsDead);
            Assert.AreEqual(0, agent.DismemberMask);
            Assert.IsFalse(agent.WasHeadPopped);
            Assert.AreEqual(Quaternion.identity, agent.transform.localRotation);
            Assert.AreEqual(Vector3.one, agent.transform.localScale);
            Assert.AreEqual(CorpseCollapsePhase.Inactive, agent.DeathCollapseDriver.Phase);

            Collider[] colliders = agent.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
                Assert.IsTrue(colliders[i].enabled, "ResetForPool must restore all hitbox colliders.");

            Renderer[] renderers = agent.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
                Assert.IsTrue(renderers[i].enabled, "ResetForPool must restore all renderers.");
        }

        [Test]
        public void Stage1_UnpooledEditModeTeardownDestroysCleanlyWithoutError()
        {
            CoopZombieAgent agent = CreateAgent("Zombie_Unpooled", entityId: 401);
            GameObject go = agent.gameObject;

            agent.DeathCollapseDriver.BeginDeathCollapse(
                agent: agent,
                poolManager: null,
                hitDirectionWorld: Vector3.forward,
                weaponId: "wpn_m9_9mm",
                isMelee: false,
                archetype: ZombieArchetype.Shambler,
                wasHeadPopped: false,
                entityId: 401);

            Assert.AreEqual(1, CoopZombieDeathCollapseDriver.ActiveCorpseCount);

            agent.DeathCollapseDriver.AdvanceCollapse(CoopZombieDeathCollapseDriver.PhaseCSinkEndTime + 0.05f);

            Assert.AreEqual(0, CoopZombieDeathCollapseDriver.ActiveCorpseCount);
            Assert.IsTrue(go == null, "Unpooled corpse should be destroyed via DestroyImmediate in EditMode.");
        }

        [Test]
        public void Stage1_MidAirDeathGroundSnapSettlesToFloorWithoutFloating()
        {
            GameObject floorGo = Track(new GameObject("TestFloor"));
            floorGo.layer = 0;
            floorGo.transform.position = new Vector3(0f, -0.50f, 0f);
            var floorCollider = floorGo.AddComponent<BoxCollider>();
            floorCollider.size = new Vector3(12f, 1f, 12f); // Top surface at y = 0.00f
            Physics.SyncTransforms();

            CoopZombieAgent midAirZombie = CreateAgent("Zombie_MidAirVault", entityId: 501);
            midAirZombie.transform.position = new Vector3(0f, 0.60f, 0f);
            midAirZombie.DeathCollapseDriver.EnvironmentLayerMaskOverride = 1 << 0;
            midAirZombie.DeathCollapseDriver.BeginDeathCollapse(
                agent: midAirZombie,
                poolManager: null,
                hitDirectionWorld: Vector3.forward,
                weaponId: "wpn_ar556_carbine",
                isMelee: false,
                archetype: ZombieArchetype.Runner,
                wasHeadPopped: false,
                entityId: 501);

            for (int i = 0; i < 14; i++)
                midAirZombie.DeathCollapseDriver.AdvanceCollapse(0.02f);

            Assert.IsTrue(midAirZombie.DeathCollapseDriver.HasGroundSnap);
            Assert.AreEqual(0f, midAirZombie.DeathCollapseDriver.GroundSnapY, 0.02f);
            Assert.AreEqual(0f, midAirZombie.transform.position.y, 0.02f);
        }

        [Test]
        public void Stage1_KineticMechanicsHeavyKickCadenceAndBarricadeBreach()
        {
            Assert.IsFalse(CoopZombieKineticMechanics.ShouldTriggerHeavyKick(ZombieArchetype.Shambler, false, 0));
            Assert.IsFalse(CoopZombieKineticMechanics.ShouldTriggerHeavyKick(ZombieArchetype.Shambler, false, 1));
            Assert.IsTrue(CoopZombieKineticMechanics.ShouldTriggerHeavyKick(ZombieArchetype.Shambler, false, 2));

            Assert.IsFalse(CoopZombieKineticMechanics.ShouldTriggerHeavyKick(ZombieArchetype.ArmoredRiot, false, 0));
            Assert.IsTrue(CoopZombieKineticMechanics.ShouldTriggerHeavyKick(ZombieArchetype.ArmoredRiot, false, 1));
            Assert.IsTrue(CoopZombieKineticMechanics.ShouldTriggerHeavyKick(ZombieArchetype.SignalHusk, false, 3));
            Assert.IsFalse(CoopZombieKineticMechanics.ShouldTriggerHeavyKick(ZombieArchetype.ArmoredRiot, true, 1));

            CoopZombieKineticMechanics.GetKickProfile(ZombieArchetype.Shambler, out float stdMult, out float stdKb);
            Assert.AreEqual(CoopZombieKineticMechanics.StandardKickDamageMultiplier, stdMult, 0.001f);
            Assert.AreEqual(CoopZombieKineticMechanics.StandardKickKnockbackMps, stdKb, 0.001f);

            CoopZombieKineticMechanics.GetKickProfile(ZombieArchetype.ArmoredRiot, out float heavyMult, out float heavyKb);
            Assert.AreEqual(CoopZombieKineticMechanics.HeavyKickDamageMultiplier, heavyMult, 0.001f);
            Assert.AreEqual(CoopZombieKineticMechanics.HeavyKickKnockbackMps, heavyKb, 0.001f);

            float tearDur = BalanceCatalog.BarricadeTearSecondsPerPlank;
            Assert.IsFalse(CoopZombieKineticMechanics.ShouldUseBarricadeBreachKick(ZombieArchetype.Shambler, false, 0, tearDur - 0.1f, tearDur));
            Assert.IsFalse(CoopZombieKineticMechanics.ShouldUseBarricadeBreachKick(ZombieArchetype.Shambler, false, 1, 0.2f, tearDur));
            Assert.IsTrue(CoopZombieKineticMechanics.ShouldUseBarricadeBreachKick(ZombieArchetype.Shambler, false, 1, tearDur - 0.2f, tearDur));
            Assert.IsTrue(CoopZombieKineticMechanics.ShouldUseBarricadeBreachKick(ZombieArchetype.ArmoredRiot, false, 0, tearDur - 0.2f, tearDur));
            Assert.IsFalse(CoopZombieKineticMechanics.ShouldUseBarricadeBreachKick(ZombieArchetype.ArmoredRiot, true, 1, tearDur - 0.1f, tearDur));
        }

        [Test]
        public void Stage1_KineticMechanicsSharpTurnTriggersAbove75DegAndRespectsCooldown()
        {
            var mechanics = new CoopZombieKineticMechanics();
            GameObject go = Track(new GameObject("Zombie_SharpTurn"));
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity; // forward = +Z

            // 45 degrees < 75 degrees -> no turn
            Assert.IsFalse(mechanics.TryBeginSharpTurn(go.transform, new Vector3(3f, 0f, 3f), false, 4.24f, 1.5f));
            Assert.IsFalse(mechanics.IsTurning);

            // Crawler never triggers Turn
            Assert.IsFalse(mechanics.TryBeginSharpTurn(go.transform, new Vector3(0f, 0f, -5f), true, 5f, 1.5f));

            // 180 degrees behind -> triggers Turn
            Assert.IsTrue(mechanics.TryBeginSharpTurn(go.transform, new Vector3(0f, 0f, -5f), false, 5f, 1.5f));
            Assert.IsTrue(mechanics.IsTurning);

            for (int i = 0; i < 25; i++)
            {
                mechanics.TickTimers(0.02f);
                mechanics.TickTurnRotation(go.transform, 0.02f);
            }

            Assert.IsFalse(mechanics.IsTurning);
            Assert.Less(Vector3.Dot(go.transform.forward, Vector3.back) - 1f, 0.01f);
            Assert.Greater(Vector3.Dot(go.transform.forward, Vector3.back), 0.99f);

            // Cooldown active -> immediate opposite turn blocked
            Assert.IsFalse(mechanics.TryBeginSharpTurn(go.transform, new Vector3(0f, 0f, 5f), false, 5f, 1.5f));

            // Expire cooldown
            mechanics.TickTimers(CoopZombieKineticMechanics.TurnCooldownSeconds);
            Assert.IsTrue(mechanics.TryBeginSharpTurn(go.transform, new Vector3(0f, 0f, 5f), false, 5f, 1.5f));
        }

        [Test]
        public void Stage1_AllTenMixamoZombieAnimationsExistOnDisk()
        {
            const string mixamoDir = "Assets/ThirdParty/Animation/mixamo zombie animation";
            string[] expectedFiles =
            {
                "Zombie Idle.fbx",
                "Walking.fbx",
                "Zombie Running.fbx",
                "Zombie Crawl (1).fbx",
                "Zombie Attack (2).fbx",
                "Zombie Kicking.fbx",
                "Zombie Reaction Hit.fbx",
                "Zombie Turn.fbx",
                "Zombie Death (1).fbx",
                "Zombie Dying (1).fbx"
            };

            for (int i = 0; i < expectedFiles.Length; i++)
            {
                string fullPath = Path.Combine(mixamoDir, expectedFiles[i]);
                Assert.IsTrue(File.Exists(fullPath), "Missing Mixamo zombie animation FBX: " + fullPath);
            }
        }

        [Test]
        public void Stage1_MeleeImpactDelayPreventsPrematureDamageAndCancelsOnStaggerOrKill()
        {
            var mechanics = new CoopZombieKineticMechanics();
            mechanics.SchedulePendingMeleeStrike(damage: 25, knockbackSpeedMps: 0f, isKick: false);

            Assert.IsTrue(mechanics.HasPendingMeleeStrike);
            Assert.IsFalse(mechanics.TickPendingMeleeStrike(0.15f, out _, out _, out _));
            Assert.IsFalse(mechanics.TickPendingMeleeStrike(0.15f, out _, out _, out _));
            Assert.IsTrue(mechanics.HasPendingMeleeStrike);

            Assert.IsTrue(mechanics.TickPendingMeleeStrike(0.08f, out int dmg, out float kb, out bool isKick));
            Assert.AreEqual(25, dmg);
            Assert.AreEqual(0f, kb, 0.001f);
            Assert.IsFalse(isKick);
            Assert.IsFalse(mechanics.HasPendingMeleeStrike);

            mechanics.SchedulePendingMeleeStrike(damage: 33, knockbackSpeedMps: 5.5f, isKick: true);
            Assert.IsFalse(mechanics.TickPendingMeleeStrike(0.25f, out _, out _, out _));
            mechanics.CancelPendingMeleeStrike();
            Assert.IsFalse(mechanics.HasPendingMeleeStrike);
            Assert.IsFalse(mechanics.TickPendingMeleeStrike(0.50f, out _, out _, out _));
        }

        [Test]
        public void Stage2_HitFlinchDirectionalSnapSettlesAndAttenuatesArmored()
        {
            CoopZombieAgent shambler = CreateAgent("Zombie_Flinch_Shambler", entityId: 601, ZombieArchetype.Shambler, maxHp: 200f);
            CoopZombieAgent riot = CreateAgent("Zombie_Flinch_Riot", entityId: 602, ZombieArchetype.ArmoredRiot, maxHp: 300f);

            float weaponScale = CoopZombieHitFlinchDriver.GetWeaponFlinchImpulseScale("wpn_ar556_carbine", isMelee: false);
            shambler.HitFlinchDriver.TriggerBulletFlinch(Vector3.forward, HitZoneKind.Head, weaponScale, ZombieArchetype.Shambler);
            riot.HitFlinchDriver.TriggerBulletFlinch(Vector3.forward, HitZoneKind.Torso, weaponScale, ZombieArchetype.ArmoredRiot);

            float shamblerChestSnap = shambler.HitFlinchDriver.ChestFlinchAngleDegrees;
            float shamblerHeadSnap = shambler.HitFlinchDriver.HeadFlinchAngleDegrees;
            float riotChestSnap = riot.HitFlinchDriver.ChestFlinchAngleDegrees;

            Assert.GreaterOrEqual(shamblerChestSnap, 10f);
            Assert.GreaterOrEqual(shamblerHeadSnap, 18f);
            Assert.AreEqual(shamblerChestSnap * 0.40f, riotChestSnap, 0.25f);
            Assert.IsTrue(shambler.HitFlinchDriver.IsFlinching);

            for (int i = 0; i < 25; i++)
                shambler.HitFlinchDriver.StepFlinch(0.01f); // 0.25s

            Assert.Less(Mathf.Abs(shambler.HitFlinchDriver.ChestFlinchAngleDegrees), 1.5f);
            Assert.Less(Mathf.Abs(shambler.HitFlinchDriver.HeadFlinchAngleDegrees), 2.0f);

            for (int i = 0; i < 25; i++)
                shambler.HitFlinchDriver.StepFlinch(0.01f); // 0.50s

            Assert.IsFalse(shambler.HitFlinchDriver.IsFlinching);

            shambler.HitFlinchDriver.TriggerBulletFlinch(Vector3.forward, HitZoneKind.Head, weaponScale, ZombieArchetype.Shambler);
            shambler.HitFlinchDriver.ResetForPool();
            Assert.IsFalse(shambler.HitFlinchDriver.IsFlinching);
            Assert.AreEqual(0f, shambler.HitFlinchDriver.ChestFlinchAngleDegrees, 0.001f);
            Assert.AreEqual(0f, shambler.HitFlinchDriver.HeadFlinchAngleDegrees, 0.001f);
        }

        [Test]
        public void Stage4_ExitWoundDecalProjectionFifoCap64ReducedGoreAndLimbImpulse()
        {
            GameObject wallGo = Track(new GameObject("ExitWoundBackWall"));
            wallGo.layer = 0;
            wallGo.transform.position = new Vector3(0f, 1.5f, 2.0f);
            var wallCol = wallGo.AddComponent<BoxCollider>();
            wallCol.size = new Vector3(6f, 4f, 1f); // Front face at z = 1.50f (1.5m behind hitPoint)
            Physics.SyncTransforms();

            GameObject vfxGo = Track(new GameObject("VfxPoolManager_Stage4"));
            var vfx = vfxGo.AddComponent<CoopVfxPoolManager>();
            vfx.Initialize(null);

            CoopGoreSettings.SetReducedGore(false);
            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.KillOrDismember,
                HitZoneKind.Head,
                new Vector3(0f, 1.5f, 0f),
                Vector3.back, // normal facing -Z -> exit dir is +Z toward wall
                isEnvironment: false,
                spDelta: 150,
                OverclockTier.Tier0);

            Assert.AreEqual(1, vfx.ExitWoundDecalCount);
            Assert.GreaterOrEqual(vfx.ActiveBloodDecals, 1);

            for (int i = 0; i < 80; i++)
            {
                vfx.TrySpawnExitWoundDecal(new Vector3(0f, 1.5f, 0f), Vector3.forward, isKillOrHeadPop: true);
            }
            Assert.LessOrEqual(vfx.ActiveBloodDecals, CoopVfxPoolManager.MaxBloodDecals);

            int exitCountBeforeReduced = vfx.ExitWoundDecalCount;
            int headPopCountBeforeReduced = vfx.HeadPopBloodBurstCount;
            CoopGoreSettings.SetReducedGore(true);
            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.KillOrDismember,
                HitZoneKind.Head,
                new Vector3(0f, 1.5f, 0f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 150,
                OverclockTier.Tier0);
            vfx.SpawnDismembermentBloodFountain(new Vector3(0f, 1.5f, 0f), Vector3.forward, isHeadPop: true);

            Assert.IsTrue(vfx.LastImpactUsedReducedGoreDust);
            Assert.AreEqual(exitCountBeforeReduced, vfx.ExitWoundDecalCount);
            Assert.AreEqual(headPopCountBeforeReduced, vfx.HeadPopBloodBurstCount);

            CoopGoreSettings.SetReducedGore(false);
            GameObject limbGo = Track(new GameObject("SeveredLimbPool_Stage4"));
            var limbPool = limbGo.AddComponent<CoopSeveredLimbPool>();
            limbPool.Initialize(null);

            float m9Mult = CoopSeveredLimbPool.GetWeaponLimbImpulseMultiplier("wpn_m9_9mm", isMelee: false);
            float m870Mult = CoopSeveredLimbPool.GetWeaponLimbImpulseMultiplier("wpn_m870_pump", isMelee: false);
            Assert.AreEqual(1.00f, m9Mult, 0.001f);
            Assert.AreEqual(2.15f, m870Mult, 0.001f);

            Assert.IsTrue(limbPool.TrySpawnSeveredLimb(DismemberFlags.Head, Vector3.up, Quaternion.identity, Vector3.forward, Color.red, 5f, m9Mult, out _));
            float m9Speed = limbPool.LastSpawnedVelocity.magnitude;

            Assert.IsTrue(limbPool.TrySpawnSeveredLimb(DismemberFlags.Head, Vector3.up, Quaternion.identity, Vector3.forward, Color.red, 5f, m870Mult, out _));
            float m870Speed = limbPool.LastSpawnedVelocity.magnitude;

            Assert.Greater(m870Speed, m9Speed * 1.6f);
        }
    }
}
