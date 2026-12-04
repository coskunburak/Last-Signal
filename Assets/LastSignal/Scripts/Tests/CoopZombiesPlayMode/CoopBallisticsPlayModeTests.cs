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
    public sealed class CoopBallisticsPlayModeTests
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
        }

        [UnityTest]
        public IEnumerator ContinuousFullAutoFiring_60Shots_AllocatesZeroBytes()
        {
            var host = new GameObject("AutoFireHost");
            _spawned.Add(host);
            var adapter = host.AddComponent<WeaponRuntimeAdapter>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog);
            adapter.EquipWeapon(new WeaponId("wpn_compact_45"), OverclockTier.Tier0, AmmoModType.None, 0);

            var target = GameObject.CreatePrimitive(PrimitiveType.Cube);
            target.transform.position = new Vector3(0f, 0f, 10f);
            _spawned.Add(target);

            yield return null;
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            // Warmup burst so runtime/physics caches settle before measuring steady-state GC
            for (int w = 0; w < 5; w++)
            {
                adapter.TickDriver(0.12f, hasQuickHands: false);
                adapter.TryFire((uint)(w + 1), Vector3.zero, Vector3.forward, out _);
            }
            loadout.GrantMaxAmmo();

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                if (loadout.ActiveSlot.AmmoInMag == 0)
                    loadout.GrantMaxAmmo();

                adapter.TickDriver(0.10f, hasQuickHands: false);
                bool fired = adapter.TryFire((uint)(100 + i), Vector3.zero, Vector3.forward, out _);
                Assert.That(fired, Is.True);
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "Steady-state ballistics and TryFire must allocate 0 bytes across 60 automatic shots.");
        }

        [UnityTest]
        public IEnumerator Mk14Scout_PenetratesFirstZombieAndHitsSecond_WhileM9StopsAtFirst()
        {
            var matchGo = new GameObject("TestMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("TestPlayer");
            _spawned.Add(playerGo);
            playerGo.AddComponent<CharacterController>();
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var cam = camGo.AddComponent<Camera>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, null);
            var adapter = playerGo.AddComponent<WeaponRuntimeAdapter>();

            CoopZombieAgent z1 = SpawnDummyZombie(201, new Vector3(0f, 0.75f, 5.0f));
            CoopZombieAgent z2 = SpawnDummyZombie(202, new Vector3(0f, 0.75f, 8.0f));

            yield return null;

            BalanceCatalog catalog = match.Catalog;
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog, match.Escrow.GetPlayer(match.LocalPlayerId), player);
            player.Initialize(match, catalog);

            ZombieArchetypeSpec shambler = catalog.Zombies[ZombieArchetype.Shambler];
            z1.Initialize(201, ZombieArchetype.Shambler, 400f, shambler, match, null, playerGo.transform, null);
            z2.Initialize(202, ZombieArchetype.Shambler, 400f, shambler, match, null, playerGo.transform, null);

            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            // M9 Tier0 stops at first target
            adapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.None, 0);
            adapter.SetAiming(true);
            float z1HpBeforeM9 = z1.CurrentHealth;
            float z2HpBeforeM9 = z2.CurrentHealth;
            Assert.That(adapter.TryFire(1u, camGo.transform.position, Vector3.forward, out _), Is.True);
            Assert.That(z1.CurrentHealth, Is.LessThan(z1HpBeforeM9));
            Assert.That(z2.CurrentHealth, Is.EqualTo(z2HpBeforeM9));

            // MK14 Scout has base PenetrationCount == 1 -> damages both z1 and z2 in a single shot
            adapter.EquipWeapon(new WeaponId("wpn_mk14_scout"), OverclockTier.Tier0, AmmoModType.None, 0);
            adapter.SetAiming(true);
            float z1HpBeforeMk14 = z1.CurrentHealth;
            float z2HpBeforeMk14 = z2.CurrentHealth;
            Assert.That(adapter.TryFire(2u, camGo.transform.position, Vector3.forward, out _), Is.True);
            Assert.That(z1.CurrentHealth, Is.LessThan(z1HpBeforeMk14));
            Assert.That(z2.CurrentHealth, Is.LessThan(z2HpBeforeMk14));
            Assert.That(adapter.Ballistics.GetResult(1).IsPenetrated, Is.True);
        }

        private CoopZombieAgent SpawnDummyZombie(int id, Vector3 pos)
        {
            var go = new GameObject($"Zombie_{id}");
            go.transform.position = pos;
            _spawned.Add(go);

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(go.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            body.transform.localScale = new Vector3(0.8f, 1.5f, 0.4f);

            var agent = go.AddComponent<CoopZombieAgent>();
            body.AddComponent<CoopZombieHitbox>().Bind(agent, isHead: false);
            return agent;
        }
    }
}
