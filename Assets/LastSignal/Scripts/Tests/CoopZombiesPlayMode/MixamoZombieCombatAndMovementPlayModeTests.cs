using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class MixamoZombieCombatAndMovementPlayModeTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            CoopZombieDeathCorpsePool.Instance?.ClearAll();
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
                _created.Add(obj);
            return obj;
        }

        private CoopZombieAgent CreateTestAgent(ZombieArchetype archetype = ZombieArchetype.Shambler, float speed = 4.0f)
        {
            var catalog = Track(ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>());
            var go = Track(new GameObject($"TestMixamoZombie_{archetype}"));
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;

            var agent = go.AddComponent<CoopZombieAgent>();
            var spec = new ZombieArchetypeSpec(archetype, 1, 1.0f, speed, 25, 0f, 60, 0.2f, 10);
            agent.Initialize(
                entityId: 901,
                archetype: archetype,
                maxHp: 200f,
                spec: spec,
                match: null,
                barricade: null,
                targetPlayer: null,
                catalog: catalog);
            return agent;
        }

#if UNITY_EDITOR
        [Test]
        public void AllZombieControllerStates_UseExclusiveMixamoClips()
        {
            var controller = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>(
                "Assets/LastSignal/Animations/CoopZombies/AC_CoopZombie.controller");
            Assert.That(controller, Is.Not.Null, "AC_CoopZombie.controller must exist.");

            AnimationClip[] clips = controller.animationClips;
            Assert.That(clips.Length, Is.GreaterThanOrEqualTo(10));

            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i];
                Assert.That(clip, Is.Not.Null);
                Assert.That(clip.name.StartsWith("Mixamo_Zombie_", StringComparison.Ordinal), Is.True,
                    $"Expected Mixamo clip name starting with 'Mixamo_Zombie_', got '{clip.name}'.");
            }
        }
#endif

        [Test]
        public void MeleeCombat_AlternatesSwipesAndHeavyKick_CommitsThroughSwing_AndBumpsSequenceId()
        {
            var mechanics = new CoopZombieKineticMechanics();
            Assert.That(mechanics.AttackSequenceId, Is.EqualTo(0));
            bool initialAlt = mechanics.UseAlternateSwipe;

            mechanics.StartAttackCommit(isKick: false);
            Assert.That(mechanics.AttackSequenceId, Is.EqualTo(1));
            Assert.That(mechanics.UseAlternateSwipe, Is.Not.EqualTo(initialAlt));
            Assert.That(mechanics.IsAttackCommitActive, Is.True);

            mechanics.StartAttackCommit(isKick: false);
            Assert.That(mechanics.AttackSequenceId, Is.EqualTo(2));
            Assert.That(mechanics.UseAlternateSwipe, Is.EqualTo(initialAlt));

            mechanics.StartAttackCommit(isKick: true);
            Assert.That(mechanics.AttackSequenceId, Is.EqualTo(3));
            Assert.That(mechanics.IsKickHoldActive, Is.True);
            Assert.That(mechanics.IsAttackCommitActive, Is.True);

            mechanics.TickTimers(CoopZombieKineticMechanics.KickAnimHoldSeconds + 0.05f);
            Assert.That(mechanics.IsAttackCommitActive, Is.False);
        }

        [Test]
        public void CloseQuartersPushKick_TriggersBelow115cm_WithCooldown()
        {
            var mechanics = new CoopZombieKineticMechanics();
            Assert.That(mechanics.ShouldTriggerCloseQuartersKick(ZombieArchetype.Shambler, isCrawler: false, distToTarget: 1.50f), Is.False);
            Assert.That(mechanics.ShouldTriggerCloseQuartersKick(ZombieArchetype.Shambler, isCrawler: true, distToTarget: 0.90f), Is.False);
            Assert.That(mechanics.ShouldTriggerCloseQuartersKick(ZombieArchetype.Shambler, isCrawler: false, distToTarget: 1.05f), Is.True);

            mechanics.MarkCloseQuartersKickUsed();
            Assert.That(mechanics.ShouldTriggerCloseQuartersKick(ZombieArchetype.Shambler, isCrawler: false, distToTarget: 1.05f), Is.False);

            mechanics.TickTimers(CoopZombieKineticMechanics.CloseQuartersKickCooldownSeconds + 0.05f);
            Assert.That(mechanics.ShouldTriggerCloseQuartersKick(ZombieArchetype.Shambler, isCrawler: false, distToTarget: 1.05f), Is.True);
        }

        [Test]
        public void RunningGapCloserLunge_CommitsForwardLungeStrike_WithinRangeAndAngle()
        {
            var mechanics = new CoopZombieKineticMechanics();
            var go = Track(new GameObject("LungeZombie"));
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;

            Assert.That(mechanics.TryBeginRunningLunge(go.transform, new Vector3(0f, 0f, 2.30f), isCrawler: false, currentMoveSpeed: 2.0f, distToTarget: 2.30f, meleeReachMeters: 1.75f), Is.False,
                "Walk speed must not trigger running lunge.");

            Assert.That(mechanics.TryBeginRunningLunge(go.transform, new Vector3(2.30f, 0f, 0f), isCrawler: false, currentMoveSpeed: 4.2f, distToTarget: 2.30f, meleeReachMeters: 1.75f), Is.False,
                "Target outside 35 deg cone must not trigger running lunge.");

            Assert.That(mechanics.TryBeginRunningLunge(go.transform, new Vector3(0f, 0f, 2.30f), isCrawler: false, currentMoveSpeed: 4.2f, distToTarget: 2.30f, meleeReachMeters: 1.75f), Is.True);
            Assert.That(mechanics.IsLunging, Is.True);

            Assert.That(mechanics.TickLungeDisplacement(0.10f, out Vector3 step), Is.True);
            Assert.That(step.z, Is.GreaterThan(0.20f));
        }

        [Test]
        public void SharpFlankTurn_SetsTurnMirrorForLeftVsRight()
        {
            var mechanics = new CoopZombieKineticMechanics();
            var go = Track(new GameObject("TurnMirrorZombie"));
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;

            Assert.That(mechanics.TryBeginSharpTurn(go.transform, new Vector3(-3f, 0f, -2f), isCrawler: false, distToTarget: 3.6f, meleeReachMeters: 1.75f), Is.True);
            Assert.That(mechanics.TurnMirror, Is.True, "Left-side turn must set TurnMirror = true.");

            mechanics.TickTimers(CoopZombieKineticMechanics.TurnDurationSeconds + CoopZombieKineticMechanics.TurnCooldownSeconds);
            mechanics.TickTurnRotation(go.transform, CoopZombieKineticMechanics.TurnDurationSeconds);
            go.transform.rotation = Quaternion.identity;

            Assert.That(mechanics.TryBeginSharpTurn(go.transform, new Vector3(3f, 0f, -2f), isCrawler: false, distToTarget: 3.6f, meleeReachMeters: 1.75f), Is.True);
            Assert.That(mechanics.TurnMirror, Is.False, "Right-side turn must set TurnMirror = false.");
        }

        [Test]
        public void Crawler_StaysGroundedInCrawl_DuringIdleAndAttack()
        {
            CoopZombieAgent agent = CreateTestAgent(ZombieArchetype.Shambler, speed: 2.0f);
            var adapter = agent.gameObject.AddComponent<ZombieRuntimeAdapter>();
            agent.SetExternalDriver(adapter);

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.Idle, 0f, isCrawler: true);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Crawl));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.AttackSwing, 0f, isCrawler: true);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Crawl));

            adapter.SetLocomotionState(CoopZombieLocomotionPhase.KickAttack, 0f, isCrawler: true);
            Assert.That(adapter.CurrentAnimState, Is.EqualTo(ZombieAnimState.Crawl));
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator DeathCorpsePool_LetsFullMixamoDeathClipFinishBeforePausingAnimator()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_Shambler.prefab");
            var catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(prefab, Is.Not.Null);

            GameObject zombieGo = Track(UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity));
            var agent = zombieGo.GetComponent<CoopZombieAgent>();
            var spec = new ZombieArchetypeSpec(ZombieArchetype.Shambler, 1, 1.0f, 2.0f, 25, 0f, 60, 0.2f, 10);
            agent.Initialize(955, ZombieArchetype.Shambler, 100f, spec, null, null, null, catalog);
            yield return null;

            CoopZombieDeathCorpsePool pool = Track(CoopZombieDeathCorpsePool.EnsureInstance().gameObject)
                .GetComponent<CoopZombieDeathCorpsePool>();
            pool.ClearAll();

            agent.ApplyDamage(500, HitZoneKind.Torso, isHeadshot: false, AmmoModType.None, attacker: null);
            yield return null;

            pool.StepAll(0.90f);
            Assert.That(pool.TryGetAgentPhase(agent, out PooledCorpsePhase phaseAt900ms, out bool pausedAt900ms), Is.True);
            Assert.That(phaseAt900ms, Is.EqualTo(PooledCorpsePhase.KnockbackCollapse),
                "Mixamo death clip (~2.9s) must still be collapsing at 0.90s instead of prematurely freezing at 0.85s.");
            Assert.That(pausedAt900ms, Is.False);

            pool.StepAll(2.50f);
            Assert.That(pool.TryGetAgentPhase(agent, out PooledCorpsePhase phaseAfterClip, out bool pausedAfterClip), Is.True);
            Assert.That(pausedAfterClip, Is.True);
            Assert.That(phaseAfterClip, Is.EqualTo(PooledCorpsePhase.GroundHold));
        }
#endif
    }
}
