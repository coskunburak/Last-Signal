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
    public sealed class S035C_ZeroGc_Query_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }

            _spawned.Clear();
        }

        [UnityTest]
        public IEnumerator ModifierAsset_PolymorphicSerializeReference_RoundTripsAllSixModulesAndEnforcesCaps()
        {
            yield return null;

            CoopGameplayModifierAsset source = ScriptableObject.CreateInstance<CoopGameplayModifierAsset>();
            _spawned.Add(source);

            source.ConfigureMetadata("test_all_modules", "All Modules Test", CoopModifierCategory.PackAPunchAmmoMod, 2500);
            source.AddModule(new StatBoostModule(StatModifierTarget.MaxHealth, 0.50f));
            source.AddModule(new StatBoostModule(StatModifierTarget.ReloadSpeed, 2.50f));
            source.AddModule(new IncendiaryBurnModule(28f, 4.0f, 2.75f, 2));
            source.AddModule(new CryoSlowModule(0.45f, 3.5f, 0.20f));
            source.AddModule(new ChainShockArcModule(85f, 6.0f, 3, 1.0f));
            source.AddModule(new ArmorPiercingModule(0.75f, 0.40f, true));
            source.AddModule(new VampiricKillHealModule(12f, 8f, 0.50f));

            string json = JsonUtility.ToJson(source);

            CoopGameplayModifierAsset restored = ScriptableObject.CreateInstance<CoopGameplayModifierAsset>();
            _spawned.Add(restored);
            JsonUtility.FromJsonOverwrite(json, restored);

            Assert.AreEqual("test_all_modules", restored.ModifierId);
            Assert.AreEqual(CoopModifierCategory.PackAPunchAmmoMod, restored.Category);
            Assert.AreEqual(7, restored.Modules.Count);
            Assert.IsInstanceOf<StatBoostModule>(restored.Modules[0]);
            Assert.IsInstanceOf<StatBoostModule>(restored.Modules[1]);
            Assert.IsInstanceOf<IncendiaryBurnModule>(restored.Modules[2]);
            Assert.IsInstanceOf<CryoSlowModule>(restored.Modules[3]);
            Assert.IsInstanceOf<ChainShockArcModule>(restored.Modules[4]);
            Assert.IsInstanceOf<ArmorPiercingModule>(restored.Modules[5]);
            Assert.IsInstanceOf<VampiricKillHealModule>(restored.Modules[6]);

            Assert.AreEqual(ElementalModKind.Incendiary, restored.GetPrimaryElementalKind());

            Assert.IsTrue(restored.TryGetModule(out ChainShockArcModule chainModule));
            Assert.AreEqual(85f, chainModule.ArcDamage, 1e-4f);
            Assert.AreEqual(3, chainModule.MaxJumps);

            Assert.IsTrue(restored.TryGetModule(out VampiricKillHealModule vampModule));
            Assert.AreEqual(12f, vampModule.HealOnKillAmount, 1e-4f);

            StatAggregateResult stats = restored.EvaluateStatAggregate();
            Assert.AreEqual(1.50f, stats.MaxHealthMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxReloadSpeedCap, stats.ReloadSpeedMultiplier, 1e-5f);

            CoopGameplayModifierAsset second = ScriptableObject.CreateInstance<CoopGameplayModifierAsset>();
            _spawned.Add(second);
            second.AddModule(new StatBoostModule(StatModifierTarget.FireRate, 1.20f));
            second.AddModule(new StatBoostModule(StatModifierTarget.MoveSpeed, 0.80f));

            StatAggregateResult combined = CoopGameplayModifierAsset.EvaluateCombinedStats(
                new[] { restored, second });
            Assert.AreEqual(ModularModifierPipelineDomain.MaxFireRateCap, combined.FireRateMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxMoveSpeedCap, combined.MoveSpeedMultiplier, 1e-5f);
        }

        [UnityTest]
        public IEnumerator QueryNearestAliveZombies_ExcludesDeadAndOutOfRange_AndSortsAscending()
        {
            yield return null;

            CoopZeroGcTargetQueryService service = new CoopZeroGcTargetQueryService();
            CoopSpatialTarget[] candidates =
            {
                new CoopSpatialTarget(101, new Vector3(9f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(102, new Vector3(2f, 0f, 0f), isAlive: false),
                new CoopSpatialTarget(103, new Vector3(4f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(104, new Vector3(15f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(105, new Vector3(1.5f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(106, new Vector3(6f, 0f, 0f), isAlive: true)
            };

            CoopSpatialTarget[] buffer = new CoopSpatialTarget[3];
            int count = service.QueryNearestAliveZombies(candidates, Vector3.zero, maxRange: 10f, buffer.AsSpan());

            Assert.AreEqual(3, count);
            Assert.AreEqual(105, buffer[0].EntityId);
            Assert.AreEqual(103, buffer[1].EntityId);
            Assert.AreEqual(106, buffer[2].EntityId);
        }

        [UnityTest]
        public IEnumerator QueryExplosionTargets_ReturnsAliveTargetsWithinRadius_SortedByDistance()
        {
            yield return null;

            CoopZeroGcTargetQueryService service = new CoopZeroGcTargetQueryService();
            CoopSpatialTarget[] candidates =
            {
                new CoopSpatialTarget(201, new Vector3(4.5f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(202, new Vector3(1.0f, 0f, 0f), isAlive: false),
                new CoopSpatialTarget(203, new Vector3(5.5f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(204, new Vector3(2.0f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(205, new Vector3(3.0f, 0f, 0f), isAlive: true)
            };

            CoopSpatialTarget[] buffer = new CoopSpatialTarget[8];
            int count = service.QueryExplosionTargets(candidates, Vector3.zero, explosionRadius: 5.0f, buffer.AsSpan());

            Assert.AreEqual(3, count);
            Assert.AreEqual(204, buffer[0].EntityId);
            Assert.AreEqual(205, buffer[1].EntityId);
            Assert.AreEqual(201, buffer[2].EntityId);
        }

        [UnityTest]
        public IEnumerator QueryChainShockJumps_HopsNearestUnvisitedTargets_WithoutRehittingInitialOrVisited()
        {
            yield return null;

            CoopZeroGcTargetQueryService service = new CoopZeroGcTargetQueryService();
            CoopSpatialTarget[] candidates =
            {
                new CoopSpatialTarget(300, new Vector3(0f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(301, new Vector3(2.0f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(302, new Vector3(3.5f, 0f, 0f), isAlive: false),
                new CoopSpatialTarget(303, new Vector3(4.5f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(304, new Vector3(7.0f, 0f, 0f), isAlive: true),
                new CoopSpatialTarget(305, new Vector3(20.0f, 0f, 0f), isAlive: true)
            };

            CoopSpatialTarget[] buffer = new CoopSpatialTarget[4];
            int count = service.QueryChainShockJumps(
                candidates,
                initialPosition: Vector3.zero,
                excludedInitialEntityId: 300,
                jumpRadius: 4.0f,
                maxJumps: 4,
                results: buffer.AsSpan());

            Assert.AreEqual(3, count);
            Assert.AreEqual(301, buffer[0].EntityId);
            Assert.AreEqual(303, buffer[1].EntityId);
            Assert.AreEqual(304, buffer[2].EntityId);
        }

        [UnityTest]
        public IEnumerator ZeroGcSpatialQueries_AllocateZeroBytes_Across100ConsecutiveQueries()
        {
            yield return null;

            CoopZeroGcTargetQueryService service = new CoopZeroGcTargetQueryService();
            CoopSpatialTarget[] candidates = new CoopSpatialTarget[64];
            for (int i = 0; i < candidates.Length; i++)
            {
                float x = (i % 16) * 1.25f;
                float z = (i / 16) * 1.50f;
                bool alive = (i % 7) != 0;
                candidates[i] = new CoopSpatialTarget(1000 + i, new Vector3(x, 0f, z), alive);
            }

            CoopSpatialTarget[] nearestBuffer = new CoopSpatialTarget[8];
            CoopSpatialTarget[] explosionBuffer = new CoopSpatialTarget[16];
            CoopSpatialTarget[] chainBuffer = new CoopSpatialTarget[4];
            Vector3 origin = new Vector3(2f, 0f, 1.5f);

            for (int w = 0; w < 4; w++)
            {
                service.QueryNearestAliveZombies(candidates, origin, 20f, nearestBuffer.AsSpan());
                service.QueryExplosionTargets(candidates, origin, 10f, explosionBuffer.AsSpan());
                service.QueryChainShockJumps(candidates, origin, 1001, 5f, 4, chainBuffer.AsSpan());
            }

            int nearestHits = 0;
            int explosionHits = 0;
            int chainHits = 0;

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                nearestHits += service.QueryNearestAliveZombies(candidates, origin, 20f, nearestBuffer.AsSpan());
                explosionHits += service.QueryExplosionTargets(candidates, origin, 10f, explosionBuffer.AsSpan());
                chainHits += service.QueryChainShockJumps(candidates, origin, 1001, 5f, 4, chainBuffer.AsSpan());
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;

            Assert.Greater(nearestHits, 0);
            Assert.Greater(explosionHits, 0);
            Assert.Greater(chainHits, 0);
            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B GC across 100 consecutive ZLinq spatial queries, got {allocated} B.");
        }
    }
}
