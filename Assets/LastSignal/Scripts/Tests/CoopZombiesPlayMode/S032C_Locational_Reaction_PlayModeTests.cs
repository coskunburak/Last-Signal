using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S032C_Locational_Reaction_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();
        private bool _originalGraphicGore;
        private int _nextEntityId = 1;

        [SetUp]
        public void SetUp()
        {
            _nextEntityId = 1;
            _originalGraphicGore = ZombieGorePreference.GraphicGoreEnabled;
            CoopGoreSettings.ResetForTests();
            CoopZombieDeathCorpsePool.Instance?.ClearAll();
        }

        [TearDown]
        public void TearDown()
        {
            CoopZombieDeathCorpsePool.Instance?.ClearAll();
            CoopSeveredLimbPool.Instance?.ClearAllLimbs();
            CoopGoreSettings.ResetForTests();
            if (ZombieGorePreference.GraphicGoreEnabled != _originalGraphicGore)
                ZombieGorePreference.SetGraphicGoreEnabled(_originalGraphicGore);

            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private CoopZombieAgent CreateTestZombie(string name = "TestZombie", ZombieArchetype archetype = ZombieArchetype.Shambler, float maxHp = 100f)
        {
            var root = Track(new GameObject(name));
            var visual = new GameObject("VisualRoot");
            visual.transform.SetParent(root.transform, false);
            var head = new GameObject("Head");
            head.transform.SetParent(visual.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.62f, 0f);

            var catalog = Track(ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>());
            var agent = root.AddComponent<CoopZombieAgent>();
            var spec = new ZombieArchetypeSpec(archetype, 1, 1.0f, 2.2f, 25, 0f, 60, 0.2f, 10);
            agent.Initialize(
                entityId: _nextEntityId++,
                archetype: archetype,
                maxHp: maxHp,
                spec: spec,
                match: null,
                barricade: null,
                targetPlayer: null,
                catalog: catalog);

            return agent;
        }

        private CoopVfxPoolManager CreateVfxPool()
        {
            var go = Track(new GameObject("TestVfxPoolManager"));
            var vfx = go.AddComponent<CoopVfxPoolManager>();
            vfx.Initialize(Track(ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>()));
            return vfx;
        }

        private CoopSeveredLimbPool CreateLimbPool()
        {
            var go = Track(new GameObject("TestSeveredLimbPool"));
            var pool = go.AddComponent<CoopSeveredLimbPool>();
            pool.Initialize(Track(ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>()));
            return pool;
        }

        [Test]
        public void ZombieDeath_ImmediatelyDisablesAllColliders_AndHandsOffToCorpsePool_WithoutInstantDestroy()
        {
            CoopZombieAgent zombie = CreateTestZombie();
            CoopZombieDeathCorpsePool corpsePool = Track(CoopZombieDeathCorpsePool.EnsureInstance().gameObject)
                .GetComponent<CoopZombieDeathCorpsePool>();
            corpsePool.ClearAll();

            Collider[] collidersBefore = zombie.GetComponentsInChildren<Collider>(true);
            Assert.That(collidersBefore.Length, Is.GreaterThan(0));

            bool killed = zombie.ApplyDamage(
                amount: 250,
                hitZone: HitZoneKind.Torso,
                isHeadshot: false,
                ammoMod: AmmoModType.None,
                attacker: null,
                hitPoint: zombie.BodyWorldCenter,
                hitDirection: Vector3.forward,
                out DismemberHitOutcome outcome);

            Assert.That(killed, Is.True);
            Assert.That(outcome.Killed, Is.True);
            Assert.That(zombie != null, Is.True, "Zombie GameObject must NOT be destroyed on death frame.");
            Assert.That(zombie.IsDead, Is.True);
            Assert.That(corpsePool.ActiveCorpseCount, Is.EqualTo(1));

            for (int i = 0; i < collidersBefore.Length; i++)
                Assert.That(collidersBefore[i].enabled, Is.False, "All zombie colliders must disable on death frame.");
        }

        [Test]
        public void CorpsePool_EnforcesHardCap12_AndResetsHeadScaleToOneOnRecycle()
        {
            CreateVfxPool();
            CoopZombieDeathCorpsePool corpsePool = Track(CoopZombieDeathCorpsePool.EnsureInstance().gameObject)
                .GetComponent<CoopZombieDeathCorpsePool>();
            corpsePool.ClearAll();

            var zombies = new CoopZombieAgent[15];
            for (int i = 0; i < zombies.Length; i++)
            {
                zombies[i] = CreateTestZombie($"Zombie_{i}");
                zombies[i].ApplyDamage(
                    amount: 500,
                    hitZone: HitZoneKind.Head,
                    isHeadshot: true,
                    ammoMod: AmmoModType.None,
                    attacker: null,
                    hitPoint: zombies[i].HeadWorldCenter,
                    hitDirection: Vector3.forward,
                    out _);

                if (i < 3)
                {
                    Assert.That(zombies[i].HitReactionPresenter.IsHeadPopped, Is.True);
                    Assert.That(zombies[i].HitReactionPresenter.CachedHeadBone.localScale, Is.EqualTo(Vector3.zero));
                }
            }

            Assert.That(corpsePool.ActiveCorpseCount, Is.EqualTo(CoopZombieDeathCorpsePool.MaxCorpsePoolCap));
            Assert.That(corpsePool.EvictionCount, Is.EqualTo(3));

            for (int i = 0; i < 3; i++)
            {
                Assert.That(zombies[i].HitReactionPresenter.IsHeadPopped, Is.False);
                Assert.That(zombies[i].HitReactionPresenter.CachedHeadBone.localScale, Is.EqualTo(Vector3.one));
            }
        }

        [Test]
        public void CorpsePool_DirectionalKnockback_WallClamp_AnimatorPause_AndSinkLifecycle()
        {
            CoopZombieDeathCorpsePool corpsePool = Track(CoopZombieDeathCorpsePool.EnsureInstance().gameObject)
                .GetComponent<CoopZombieDeathCorpsePool>();
            corpsePool.ClearAll();

            // Place an environment wall 1.10 m behind the zombie along +Z
            var wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.name = "TestEnvironmentWall";
            wall.transform.position = new Vector3(0f, 1.0f, 1.60f);
            wall.transform.localScale = new Vector3(4f, 3f, 1f); // Front face at z = 1.10
            Physics.SyncTransforms();

            CoopZombieAgent shotgunZombie = CreateTestZombie("ShotgunZombie");
            shotgunZombie.transform.position = Vector3.zero;
            var anim = shotgunZombie.gameObject.AddComponent<Animator>();
            shotgunZombie.HitReactionPresenter.RebindRig();

            corpsePool.SpawnPooledDeath(
                shotgunZombie,
                poolManager: null,
                shotgunZombie.HitReactionPresenter,
                hitDirectionWorld: Vector3.forward,
                weaponId: "wpn_m870_pump",
                isMelee: false,
                distanceToAttackerMeters: 2.5f,
                ZombieArchetype.Shambler,
                wasHeadPopped: false,
                entityId: 1);

            Assert.That(corpsePool.LastWasWallClamped, Is.True);
            Assert.That(corpsePool.LastClampedSlideDistanceMeters, Is.LessThanOrEqualTo(0.80f));

            // Micro hit-stop (25 ms) keeps Animator paused initially
            Assert.That(anim.speed, Is.EqualTo(0f));
            corpsePool.StepAll(0.030f);
            Assert.That(corpsePool.TryGetAgentPhase(shotgunZombie, out PooledCorpsePhase phaseAfterHitStop, out bool pausedEarly), Is.True);
            Assert.That(phaseAfterHitStop, Is.EqualTo(PooledCorpsePhase.KnockbackCollapse));
            Assert.That(pausedEarly, Is.False);

            // Step past 0.85s -> Animator pauses for static ground hold
            corpsePool.StepAll(0.90f);
            Assert.That(corpsePool.TryGetAgentPhase(shotgunZombie, out PooledCorpsePhase holdPhase, out bool pausedAtHold), Is.True);
            Assert.That(holdPhase, Is.EqualTo(PooledCorpsePhase.GroundHold));
            Assert.That(pausedAtHold, Is.True);
            Assert.That(anim.speed, Is.EqualTo(0f));

            // Step into sink phase (2.35s .. 2.80s)
            corpsePool.StepAll(1.60f);
            Assert.That(corpsePool.TryGetAgentPhase(shotgunZombie, out PooledCorpsePhase sinkPhase, out _), Is.True);
            Assert.That(sinkPhase, Is.EqualTo(PooledCorpsePhase.GroundSink));
            Assert.That(shotgunZombie.transform.position.y, Is.LessThan(0f));

            // Step past total lifetime -> recycled without Destroy
            corpsePool.StepAll(0.50f);
            Assert.That(corpsePool.ActiveCorpseCount, Is.EqualTo(0));
            Assert.That(corpsePool.RecycledCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(shotgunZombie != null, Is.True);
            Assert.That(anim.speed, Is.EqualTo(1.0f));
        }

        [Test]
        public void MicroHitStop_FreezesOnlyZombieAnimatorFor25ms_NeverModifiesTimeScale()
        {
            Time.timeScale = 1.0f;
            CoopZombieAgent zombie = CreateTestZombie("HitStopZombie");
            var anim = zombie.gameObject.AddComponent<Animator>();
            zombie.HitReactionPresenter.RebindRig();

            zombie.HitReactionPresenter.HandleDamageImpact(
                HitZoneKind.Torso,
                damageRatioOfMaxHp: 1.0f,
                isLethal: true,
                isHeavyOrBoss: false,
                instaDismemberActive: false,
                hitPoint: zombie.BodyWorldCenter,
                bulletDirectionWorld: Vector3.forward,
                weaponId: BalanceCatalog.QuickMeleeWeaponId,
                isMelee: true,
                simTimeOverride: 1.0f);

            Assert.That(Time.timeScale, Is.EqualTo(1.0f), "Local zombie hit-stop must NEVER pause Time.timeScale.");
            Assert.That(zombie.HitReactionPresenter.IsMicroHitStopActive, Is.True);
            Assert.That(anim.speed, Is.EqualTo(0f));

            zombie.HitReactionPresenter.StepReaction(0.030f);
            Assert.That(zombie.HitReactionPresenter.IsMicroHitStopActive, Is.False);
            Assert.That(anim.speed, Is.EqualTo(1.0f));
        }

        [Test]
        public void ReducedGoreParity_PreservesCrawlerFlinchAndMicroStagger_WhileSwappingBloodForDustAndSkippingLimbs()
        {
            CoopVfxPoolManager vfx = CreateVfxPool();
            CoopSeveredLimbPool limbPool = CreateLimbPool();
            CoopGoreSettings.SetReducedGore(true);

            CoopZombieAgent zombie = CreateTestZombie("ReducedGoreZombie", ZombieArchetype.Shambler, maxHp: 200f);

            // Non-lethal leg shot triggers Crawler + flinch + micro-stagger, but skips severed limb mesh
            bool killedLeg = zombie.ApplyDamage(
                amount: 95,
                hitZone: HitZoneKind.LeftLeg,
                isHeadshot: false,
                ammoMod: AmmoModType.None,
                attacker: null,
                hitPoint: zombie.transform.position + Vector3.up * 0.35f,
                hitDirection: Vector3.forward,
                out _);

            Assert.That(killedLeg, Is.False);
            Assert.That(zombie.IsCrawler, Is.True);
            Assert.That(zombie.HitReactionPresenter.IsFlinchActive, Is.True);
            Assert.That(zombie.HitReactionPresenter.IsMicroStaggered, Is.True);
            Assert.That(limbPool.ActiveLimbCount, Is.EqualTo(0), "Reduced Gore must skip severed limb meshes.");

            // Lethal headshot under Reduced Gore uses ReducedGoreDustColor instead of crimson head-pop blood/decal
            int decalsBefore = vfx.ActiveBloodDecals;
            bool killedHead = zombie.ApplyDamage(
                amount: 500,
                hitZone: HitZoneKind.Head,
                isHeadshot: true,
                ammoMod: AmmoModType.None,
                attacker: null,
                hitPoint: zombie.HeadWorldCenter,
                hitDirection: Vector3.forward,
                out _);

            Assert.That(killedHead, Is.True);
            Assert.That(vfx.LastImpactUsedReducedGoreDust, Is.True);
            Assert.That(vfx.ActiveBloodDecals, Is.EqualTo(decalsBefore));
            Assert.That(zombie.HitReactionPresenter.IsHeadPopped, Is.False);
        }

        [Test]
        public void SteadyStateHitReactionsAndCorpsePool_AllocateZeroBytesPerFrame()
        {
            CreateVfxPool();
            CoopZombieDeathCorpsePool corpsePool = Track(CoopZombieDeathCorpsePool.EnsureInstance().gameObject)
                .GetComponent<CoopZombieDeathCorpsePool>();
            corpsePool.ClearAll();

            const int ZombieCount = 40;
            var zombies = new CoopZombieAgent[ZombieCount];
            for (int i = 0; i < ZombieCount; i++)
                zombies[i] = CreateTestZombie($"PerfZombie_{i}", ZombieArchetype.Shambler, maxHp: 500f);

            // Warmup hits and one corpse cycle before measurement
            for (int i = 0; i < ZombieCount; i++)
            {
                zombies[i].HitReactionPresenter.HandleDamageImpact(
                    HitZoneKind.Torso,
                    0.1f,
                    isLethal: false,
                    isHeavyOrBoss: false,
                    instaDismemberActive: false,
                    hitPoint: zombies[i].BodyWorldCenter,
                    bulletDirectionWorld: Vector3.forward,
                    weaponId: "wpn_ar556_carbine",
                    isMelee: false,
                    simTimeOverride: 1.0f);
                zombies[i].HitReactionPresenter.StepReaction(0.016f);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 10; frame++)
            {
                float simTime = 2.0f + frame * 0.1f;
                for (int i = 0; i < ZombieCount; i++)
                {
                    if ((frame % 5) == 0 && (i & 3) == 0)
                    {
                        zombies[i].HitReactionPresenter.HandleDamageImpact(
                            HitZoneKind.LeftArm,
                            0.1f,
                            isLethal: false,
                            isHeavyOrBoss: false,
                            instaDismemberActive: false,
                            hitPoint: zombies[i].BodyWorldCenter,
                            bulletDirectionWorld: Vector3.forward,
                            weaponId: "wpn_ar556_carbine",
                            isMelee: false,
                            simTimeOverride: simTime);
                    }
                    zombies[i].HitReactionPresenter.StepReaction(0.016f);
                }
                corpsePool.StepAll(0.016f);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

            Assert.That(allocated, Is.EqualTo(0L), "Steady-state hit reactions across 40 zombies must allocate 0 B/frame.");
        }
    }
}
