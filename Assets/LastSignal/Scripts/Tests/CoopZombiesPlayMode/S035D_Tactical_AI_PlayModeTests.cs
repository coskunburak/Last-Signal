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
    [TestFixture]
    public sealed class S035D_Tactical_AI_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();

        [SetUp]
        public void SetUp()
        {
            CoopSpecialInfectedGoapHub.ResetForTests();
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
            CoopSpecialInfectedGoapHub.ResetForTests();
        }

        [UnityTest]
        public IEnumerator GoapBrain_ResolvesArchetypeGoalsAndActions_ForStalkerHowlerAndBreacher()
        {
            yield return null;

            CoopSpecialInfectedGoapBrain stalker = CreateGoapBrain("S035D_Stalker", 101, SpecialInfectedArchetype.Stalker, new Vector3(0f, 0f, 10f));
            CoopSpecialInfectedGoapBrain howler = CreateGoapBrain("S035D_Howler", 102, SpecialInfectedArchetype.Howler, new Vector3(0f, 0f, 14f));
            CoopSpecialInfectedGoapBrain breacher = CreateGoapBrain("S035D_Breacher", 103, SpecialInfectedArchetype.Breacher, new Vector3(4f, 0f, 8f));

            Vector3 playerPos = Vector3.zero;
            Vector3 barricadePos = new Vector3(3f, 0f, 4f);

            stalker.SetTacticalSensors(playerPos, playerAimingAtSelf: false, hasWeakBarricadeNearby: false, barricadePos, 1f, abilityOffCooldown: true);
            howler.SetTacticalSensors(playerPos, playerAimingAtSelf: false, hasWeakBarricadeNearby: false, barricadePos, 1f, abilityOffCooldown: true);
            breacher.SetTacticalSensors(playerPos, playerAimingAtSelf: false, hasWeakBarricadeNearby: true, barricadePos, 1f, abilityOffCooldown: true);

            Vector3 stalkerDest = playerPos;
            Vector3 howlerDest = playerPos;
            Vector3 breacherDest = playerPos;

            stalker.TickBrain(0.05f, ref stalkerDest, out bool stalkerHold);
            howler.TickBrain(0.05f, ref howlerDest, out bool howlerHold);
            breacher.TickBrain(0.05f, ref breacherDest, out bool breacherHold);

            CoopSpecialInfectedGoapHub.FlushPendingJobs();

            stalker.TickBrain(0.016f, ref stalkerDest, out stalkerHold);
            howler.TickBrain(0.016f, ref howlerDest, out howlerHold);
            breacher.TickBrain(0.016f, ref breacherDest, out breacherHold);

            Assert.AreEqual(TacticalGoalKind.FlankPlayer, stalker.ActiveGoalKind);
            Assert.AreEqual("MoveToFlankAction", stalker.ActiveGoapActionName);
            Assert.IsFalse(stalkerHold);
            Assert.Greater(Mathf.Abs(stalkerDest.x), 3f);

            Assert.AreEqual(TacticalGoalKind.MaintainScreamRange, howler.ActiveGoalKind);
            Assert.AreEqual("EmitHowlAction", howler.ActiveGoapActionName);
            Assert.IsTrue(howlerHold);

            Assert.AreEqual(TacticalGoalKind.BreachWeakestBarricade, breacher.ActiveGoalKind);
            Assert.AreEqual("BreachBarricadeAction", breacher.ActiveGoapActionName);
            Assert.IsFalse(breacherHold);
            Assert.Less(Vector3.Distance(breacherDest, barricadePos), 0.1f);

            // Clearing the weak barricade after 0.25s replan switches Breacher to MeleeRushAction.
            breacher.SetTacticalSensors(playerPos, playerAimingAtSelf: false, hasWeakBarricadeNearby: false, barricadePos, 1f, abilityOffCooldown: true);
            breacher.TickBrain(0.26f, ref breacherDest, out _);
            CoopSpecialInfectedGoapHub.FlushPendingJobs();
            breacher.TickBrain(0.016f, ref breacherDest, out _);

            Assert.AreEqual(TacticalGoalKind.DirectChase, breacher.ActiveGoalKind);
            Assert.AreEqual("MeleeRushAction", breacher.ActiveGoapActionName);
        }

        [UnityTest]
        public IEnumerator GoapPlannerCap_AllowsMaxSixConcurrentSpecials_AndFallsBackOverflowToDirectChase()
        {
            yield return null;

            var brains = new CoopSpecialInfectedGoapBrain[8];
            for (int i = 0; i < brains.Length; i++)
            {
                brains[i] = CreateGoapBrain(
                    $"S035D_Cap_{i}",
                    200 + i,
                    SpecialInfectedArchetype.Stalker,
                    new Vector3(i * 1.5f, 0f, 10f));
                brains[i].SetTacticalSensors(Vector3.zero, false, false, Vector3.zero, 1f, true);
            }

            Assert.AreEqual(SpecialInfectedTacticsDomain.MaxConcurrentGoapAgents, CoopSpecialInfectedGoapHub.ActiveGoapAgentCount);

            for (int i = 0; i < 6; i++)
                Assert.IsTrue(brains[i].HasGoapPlannerSlot, $"Slot {i} should be active.");

            Assert.IsFalse(brains[6].HasGoapPlannerSlot);
            Assert.IsFalse(brains[7].HasGoapPlannerSlot);

            Vector3 overflowDest = new Vector3(99f, 0f, 99f);
            brains[6].TickBrain(0.016f, ref overflowDest, out bool hold);
            Assert.AreEqual(TacticalGoalKind.DirectChase, brains[6].ActiveGoalKind);
            Assert.AreEqual(Vector3.zero, overflowDest);
            Assert.IsFalse(hold);

            // Release one slot and confirm overflow special acquires the freed planner slot on next 0.25s check.
            brains[0].gameObject.SetActive(false);
            Assert.AreEqual(5, CoopSpecialInfectedGoapHub.ActiveGoapAgentCount);

            brains[6].TickBrain(0.26f, ref overflowDest, out _);
            Assert.IsTrue(brains[6].HasGoapPlannerSlot);
            Assert.AreEqual(6, CoopSpecialInfectedGoapHub.ActiveGoapAgentCount);
        }

        [UnityTest]
        public IEnumerator BossBehaviorTreeDriver_ExecutesPrioritySelectorBranches_AndUpdatesTreeStats()
        {
            yield return null;

            GameObject bossGo = new GameObject("S035D_BossBt");
            _spawned.Add(bossGo);
            CoopBossBehaviorTreeDriver driver = bossGo.AddComponent<CoopBossBehaviorTreeDriver>();
            driver.EnsureInitialized();

            Assert.IsTrue(driver.HasValidTree);
            Assert.AreEqual("SignalHuskBossTree", driver.TreeName);
            Assert.AreEqual(4, driver.SelectorBranchCount);

            Vector3 playerPos = new Vector3(0f, 0f, 3f);
            Vector3 barricadePos = new Vector3(2f, 0f, 2f);

            // 1. EnragedSlam beats all lower branches when HP <= 0.50, range <= 4.5m, slam off cooldown.
            driver.SetBossCombatContext(0.40f, 3.0f, true, true, true, playerPos, barricadePos);
            Assert.AreEqual(BossBehaviorActionKind.EnragedSlam, driver.TickTree(0.016f));
            Assert.IsTrue(driver.LastTickSucceeded);

            // 2. TelegraphedRoar beats BarricadeSmash and HeavyChase when slam is unavailable.
            driver.SetBossCombatContext(0.85f, 9.0f, true, true, false, playerPos, barricadePos);
            Assert.AreEqual(BossBehaviorActionKind.TelegraphedRoar, driver.TickTree(0.016f));

            // 3. BarricadeSmash beats HeavyChase when roar is on cooldown and weak barricade is nearby.
            driver.SetBossCombatContext(0.85f, 9.0f, true, false, false, playerPos, barricadePos);
            Assert.AreEqual(BossBehaviorActionKind.BarricadeSmash, driver.TickTree(0.016f));

            // 4. HeavyChase fallback when no special condition is met.
            driver.SetBossCombatContext(0.85f, 9.0f, false, false, false, playerPos, barricadePos);
            Assert.AreEqual(BossBehaviorActionKind.HeavyChase, driver.TickTree(0.016f));

            Assert.AreEqual(1, driver.EnragedSlamCount);
            Assert.AreEqual(1, driver.TelegraphedRoarCount);
            Assert.AreEqual(1, driver.BarricadeSmashCount);
            Assert.AreEqual(1, driver.HeavyChaseCount);
            Assert.AreEqual(4, driver.TreeTickCount);
        }

        [UnityTest]
        public IEnumerator CoopZombieAgent_DelegatesToOptionalTacticalBrain_WithZeroOverheadForShamblers()
        {
            yield return null;

            GameObject shamblerGo = new GameObject("S035D_Shambler");
            _spawned.Add(shamblerGo);
            CoopZombieAgent shambler = shamblerGo.AddComponent<CoopZombieAgent>();
            shambler.InitializeSpawn(301, ZombieArchetype.Shambler, 100f, 3f, Vector3.zero);

            Assert.IsNull(shambler.TacticalBrain);
            shambler.StepTimeSliced(0.10f, new Vector3(0f, 0f, 12f), hasValidTarget: true);
            Assert.AreEqual(0, CoopSpecialInfectedGoapHub.ActiveGoapAgentCount);

            GameObject bossGo = new GameObject("S035D_BossAgent");
            _spawned.Add(bossGo);
            CoopBossBehaviorTreeDriver bossBt = bossGo.AddComponent<CoopBossBehaviorTreeDriver>();
            bossBt.EnsureInitialized();
            CoopZombieAgent bossAgent = bossGo.AddComponent<CoopZombieAgent>();
            bossAgent.InitializeSpawn(302, ZombieArchetype.SignalHusk, 1500f, 4f, Vector3.zero);
            bossAgent.SetTacticalAiBrain(bossBt);

            Assert.AreSame(bossBt, bossAgent.TacticalBrain);
            bossAgent.StepTimeSliced(0.10f, new Vector3(0f, 0f, 12f), hasValidTarget: true);
            Assert.GreaterOrEqual(bossBt.TreeTickCount, 1);
            Assert.AreEqual(BossBehaviorActionKind.HeavyChase, bossBt.LastExecutedAction);
        }

        [UnityTest]
        public IEnumerator SteadyStateTicks_AllocateZeroBytes_ForSixGoapBrainsAndBossBehaviorTree()
        {
            yield return null;

            var brains = new CoopSpecialInfectedGoapBrain[SpecialInfectedTacticsDomain.MaxConcurrentGoapAgents];
            Vector3 playerPos = Vector3.zero;
            Vector3 barricadePos = new Vector3(2f, 0f, 5f);

            for (int i = 0; i < brains.Length; i++)
            {
                SpecialInfectedArchetype arch = i switch
                {
                    0 or 1 => SpecialInfectedArchetype.Stalker,
                    2 or 3 => SpecialInfectedArchetype.Howler,
                    _ => SpecialInfectedArchetype.Breacher
                };
                brains[i] = CreateGoapBrain($"S035D_ZeroGc_{i}", 400 + i, arch, new Vector3(i * 2f + 1f, 0f, 12f));
                brains[i].SetTacticalSensors(playerPos, false, arch == SpecialInfectedArchetype.Breacher, barricadePos, 1f, true);
            }

            GameObject bossGo = new GameObject("S035D_ZeroGcBoss");
            _spawned.Add(bossGo);
            CoopBossBehaviorTreeDriver bossBt = bossGo.AddComponent<CoopBossBehaviorTreeDriver>();
            bossBt.EnsureInitialized();
            bossBt.SetBossCombatContext(0.85f, 10f, false, false, false, playerPos, barricadePos);

            // Warm up initial GOAP job resolution, sensors, action runners, and replan interval paths.
            Vector3 dest = Vector3.zero;
            for (int i = 0; i < brains.Length; i++)
                brains[i].TickBrain(0.30f, ref dest, out _);
            CoopSpecialInfectedGoapHub.FlushPendingJobs();

            for (int w = 0; w < 10; w++)
            {
                for (int i = 0; i < brains.Length; i++)
                    brains[i].TickBrain(0.05f, ref dest, out _);
                bossBt.TickTree(0.05f);
            }
            CoopSpecialInfectedGoapHub.FlushPendingJobs();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 60; frame++)
            {
                for (int i = 0; i < brains.Length; i++)
                    brains[i].TickBrain(0.016f, ref dest, out _);
                bossBt.TickTree(0.016f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;

            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B steady-state GC across 60 frames (6 GOAP + 1 Boss BT), got {allocated} B.");
        }

        private CoopSpecialInfectedGoapBrain CreateGoapBrain(
            string objectName,
            int entityId,
            SpecialInfectedArchetype archetype,
            Vector3 worldPos)
        {
            GameObject go = new GameObject(objectName);
            go.transform.position = worldPos;
            _spawned.Add(go);

            CoopSpecialInfectedGoapBrain brain = go.AddComponent<CoopSpecialInfectedGoapBrain>();
            brain.Configure(entityId, archetype);
            return brain;
        }
    }
}
