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
    public sealed class F4_S07_MicroDestructionProps_PlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
            CleanupAutoCreatedSingleton(CoopArterialSprayPool.Instance);
            CleanupAutoCreatedSingleton(CoopBallisticGibPool.Instance);
            CleanupAutoCreatedSingleton(CoopExpandingBloodDecalPool.Instance);
            CleanupAutoCreatedSingleton(CoopGoreCrunchAudioController.Instance);
            CleanupAutoCreatedSingleton(CoopJaggedStumpPool.Instance);
        }

        private static void CleanupAutoCreatedSingleton(Component instance)
        {
            if (instance != null)
                UnityEngine.Object.DestroyImmediate(instance.gameObject);
        }

        [UnityTest]
        public IEnumerator ShootableLightFixture_FlickersOnLightHit_AndExtinguishesInstantlyOnArcDisruptor()
        {
            var poolGo = new GameObject("ProjectilePool");
            _spawned.Add(poolGo);
            var projectilePool = poolGo.AddComponent<CoopBallisticProjectilePool>();
            projectilePool.ResetTelemetryAndPool();

            var debrisGo = new GameObject("DebrisPool");
            _spawned.Add(debrisGo);
            var debrisPool = debrisGo.AddComponent<CoopImpactDebrisPool>();
            debrisPool.EnsurePrewarmed();

            var regGo = new GameObject("PropRegistry");
            _spawned.Add(regGo);
            var registry = regGo.AddComponent<CoopDestructiblePropRegistry>();

            var lampGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lampGo.transform.position = new Vector3(0f, 2.2f, 5f);
            var light = lampGo.AddComponent<Light>();
            light.intensity = 2.0f;
            var prop = lampGo.AddComponent<CoopDestructibleProp>();
            prop.Configure(DestructiblePropArchetype.LightFixture, propNetId: 10, isAuthoritative: true, controlledLight: light);
            registry.RegisterProp(prop);
            _spawned.Add(lampGo);

            yield return null;
            Physics.SyncTransforms();

            // Light pistol hit (12 dmg via direct or low-damage test) puts fixture into flickering DamagedOrIgnited
            prop.ApplyImpactDamage(12f, isEnergyArc: false, lampGo.transform.position, Vector3.back, out _, out _);
            Assert.That(prop.Stage, Is.EqualTo(DestructiblePropStage.DamagedOrIgnited));

            // Arc-Relay Disruptor shot extinguishes bulb instantly
            projectilePool.LaunchSingleProjectile(
                1u, 0, 1, new WeaponId("wpn_arc_disruptor"), OverclockTier.Tier0, AmmoModType.None,
                new Vector3(0f, 2.2f, 0f), Vector3.forward, 85f);
            for (int s = 0; s < 5; s++)
                projectilePool.StepPool(0.01f);

            Assert.That(prop.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(light.enabled, Is.False);
            Assert.That(debrisPool.TotalChunksSpawned, Is.GreaterThan(0));

            prop.ResetForNewMatch();
            Assert.That(prop.Stage, Is.EqualTo(DestructiblePropStage.Intact));
            Assert.That(light.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator WoodenCrate_ShattersInOneCloseM870ShotgunBlast_AndDisablesCollider()
        {
            var poolGo = new GameObject("ProjectilePool");
            _spawned.Add(poolGo);
            poolGo.AddComponent<CoopBallisticProjectilePool>().ResetTelemetryAndPool();

            var debrisGo = new GameObject("DebrisPool");
            _spawned.Add(debrisGo);
            var debrisPool = debrisGo.AddComponent<CoopImpactDebrisPool>();
            debrisPool.EnsurePrewarmed();

            var regGo = new GameObject("PropRegistry");
            _spawned.Add(regGo);
            regGo.AddComponent<CoopDestructiblePropRegistry>();

            var host = new GameObject("ShooterHost");
            _spawned.Add(host);
            var adapter = host.AddComponent<WeaponRuntimeAdapter>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog);
            adapter.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);

            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.transform.position = new Vector3(0f, 0.7f, 2.5f);
            crate.transform.localScale = new Vector3(1.4f, 1.4f, 1.4f);
            crate.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            Collider crateCol = crate.GetComponent<Collider>();
            var prop = crate.AddComponent<CoopDestructibleProp>();
            prop.Configure(DestructiblePropArchetype.WoodenCrate, propNetId: 20, isAuthoritative: true);
            _spawned.Add(crate);

            yield return null;
            Physics.SyncTransforms();

            Assert.That(adapter.TryFire(10u, new Vector3(0f, 0.7f, 0f), Vector3.forward, out _), Is.True);

            Assert.That(prop.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(crateCol.enabled, Is.False);
            Assert.That(debrisPool.ActiveDebrisCount, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator PressurizedBarrel_IgnitesFuseOnFirstHit_ThenDetonatesAndDamagesNearbyZombie()
        {
            var poolGo = new GameObject("ProjectilePool");
            _spawned.Add(poolGo);
            var projectilePool = poolGo.AddComponent<CoopBallisticProjectilePool>();
            projectilePool.ResetTelemetryAndPool();

            var regGo = new GameObject("PropRegistry");
            _spawned.Add(regGo);
            regGo.AddComponent<CoopDestructiblePropRegistry>();

            var matchGo = new GameObject("TestMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("PlayerTarget");
            playerGo.transform.position = new Vector3(0f, 0f, -10f);
            _spawned.Add(playerGo);

            // Spawn dummy zombie 2.0m from explosive barrel
            var zombieGo = new GameObject("BarrelTestZombie");
            zombieGo.transform.position = new Vector3(2.0f, 0f, 5.0f);
            _spawned.Add(zombieGo);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(zombieGo.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            body.transform.localScale = new Vector3(0.8f, 1.5f, 0.4f);
            var zombie = zombieGo.AddComponent<CoopZombieAgent>();
            body.AddComponent<CoopZombieHitbox>().Bind(zombie, isHead: false);

            var barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.transform.position = new Vector3(0f, 0.6f, 5f);
            barrel.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            var prop = barrel.AddComponent<CoopDestructibleProp>();
            prop.Configure(
                DestructiblePropArchetype.PressurizedExplosiveBarrel,
                propNetId: 30,
                isAuthoritative: true,
                blastRadiusMeters: 5.5f,
                blastDamage: 260f);
            _spawned.Add(barrel);

            yield return null;

            ZombieArchetypeSpec shambler = match.Catalog.Zombies[ZombieArchetype.Shambler];
            zombie.Initialize(901, ZombieArchetype.Shambler, 400f, shambler, match, null, playerGo.transform, null);
            Physics.SyncTransforms();

            float hpBefore = zombie.CurrentHealth;

            // Single AR-556 hit (36 structural dmg) punctures 80 HP barrel -> ignites 1.80s fuse
            projectilePool.LaunchSingleProjectile(
                30u, 0, 1, new WeaponId("wpn_ar556_carbine"), OverclockTier.Tier0, AmmoModType.None,
                new Vector3(0f, 0.6f, 0f), Vector3.forward, 95f);
            for (int s = 0; s < 5; s++)
                projectilePool.StepPool(0.01f);

            Assert.That(prop.Stage, Is.EqualTo(DestructiblePropStage.DamagedOrIgnited));
            Assert.That(prop.IsFuseActive, Is.True);

            // Step fuse 1.85s -> detonates and damages nearby zombie
            prop.StepProp(1.0f);
            Assert.That(prop.Stage, Is.EqualTo(DestructiblePropStage.DamagedOrIgnited));
            prop.StepProp(0.85f);

            Assert.That(prop.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(prop.BlastDamagedZombieCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(zombie.CurrentHealth, Is.LessThan(hpBefore));
        }

        [UnityTest]
        public IEnumerator RemoteStageSyncPacket_ReplicatesDestructionIn4Bytes_WithZeroGc()
        {
            var hostRegGo = new GameObject("HostRegistry");
            _spawned.Add(hostRegGo);
            var hostRegistry = hostRegGo.AddComponent<CoopDestructiblePropRegistry>();

            var hostCrateGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            hostCrateGo.transform.position = new Vector3(0f, 0.7f, 5f);
            var hostProp = hostCrateGo.AddComponent<CoopDestructibleProp>();
            hostProp.Configure(DestructiblePropArchetype.WoodenCrate, propNetId: 77, isAuthoritative: true);
            hostRegistry.RegisterProp(hostProp);
            _spawned.Add(hostCrateGo);

            // Simulated remote prop sharing registry lookup API (configured non-authoritative)
            var remoteCrateGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            remoteCrateGo.transform.position = new Vector3(10f, 0.7f, 5f);
            var remoteProp = remoteCrateGo.AddComponent<CoopDestructibleProp>();
            remoteProp.Configure(DestructiblePropArchetype.WoodenCrate, propNetId: 78, isAuthoritative: false);
            hostRegistry.RegisterProp(remoteProp);
            _spawned.Add(remoteCrateGo);

            var wireBuffer = new byte[DestructiblePropStatePacket.WireByteSize];

            yield return null;

            // Warmup encode/decode & StepProp
            var warmPacket = new DestructiblePropStatePacket(77, DestructiblePropStage.DamagedOrIgnited, false, false);
            DestructiblePropDomain.EncodePacket(in warmPacket, wireBuffer);
            DestructiblePropDomain.TryDecodePacket(wireBuffer, out _);
            remoteProp.StepProp(0.016f);

            // Host destroys prop 77 -> encodes 4-byte packet -> decode & apply on remote prop 78
            hostProp.ApplyImpactDamage(120f, isEnergyArc: false, Vector3.zero, Vector3.up, out bool stageChanged, out _);
            Assert.That(stageChanged, Is.True);
            Assert.That(hostRegistry.TotalAuthoritativeStageBroadcasts, Is.GreaterThanOrEqualTo(1));

            DestructiblePropStatePacket hostPacket = hostRegistry.LastBroadcastPacket;
            var remappedPacket = new DestructiblePropStatePacket(
                78, hostPacket.StageEnum, hostPacket.IsExplosionDetonation, hostPacket.IsArcShortCircuit);

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            int bytesWritten = DestructiblePropDomain.EncodePacket(in remappedPacket, wireBuffer);
            Assert.That(bytesWritten, Is.EqualTo(4));
            bool decodedOk = DestructiblePropDomain.TryDecodePacket(wireBuffer, out DestructiblePropStatePacket decoded);
            Assert.That(decodedOk, Is.True);
            bool applied = hostRegistry.ApplyRemoteStagePacket(in decoded);
            Assert.That(applied, Is.True);

            for (int f = 0; f < 60; f++)
                remoteProp.StepProp(0.016f);

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(remoteProp.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(remoteCrateGo.GetComponent<Collider>().enabled, Is.False);
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "4-byte destructible prop replication and stepping must allocate 0 bytes.");
        }
    }
}
