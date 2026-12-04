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
    public sealed class CoopReloadAndSwarmGracePlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        [UnityTest]
        public IEnumerator Adapter_PreservesMagOutStageOnInterrupt_AndSupportsM870FireCancel()
        {
            var go = new GameObject("AdapterHost");
            _spawned.Add(go);
            var adapter = go.AddComponent<WeaponRuntimeAdapter>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog);

            yield return null;

            // Consume all rounds in M9 and begin dry reload (1.7s)
            for (int i = 0; i < 15; i++)
            {
                adapter.TickDriver(0.20f, hasQuickHands: false);
                Assert.That(adapter.TryFire((uint)(i + 1), Vector3.zero, Vector3.forward, out _), Is.True);
            }

            adapter.BeginOrResumeReload(hasQuickHands: false);
            adapter.TickDriver(0.50f, hasQuickHands: false); // ~29.4% -> MagOut (stage 2)
            Assert.That(adapter.IsReloading, Is.True);
            Assert.That(adapter.CurrentReloadStage, Is.EqualTo((byte)MechanicalReloadStage.MagOut));

            adapter.InterruptReloadForAction();
            Assert.That(adapter.IsReloading, Is.False);
            Assert.That(adapter.SavedReloadStage, Is.EqualTo((byte)MechanicalReloadStage.MagOut));

            adapter.BeginOrResumeReload(hasQuickHands: false);
            Assert.That(adapter.CurrentReloadStage, Is.EqualTo((byte)MechanicalReloadStage.MagOut));

            // Switch to M870 Pump and verify shell loading + fire-cancel
            adapter.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);
            Assert.That(adapter.TryFire(100u, Vector3.zero, Vector3.forward, out _), Is.True);
            adapter.TickDriver(0.80f, hasQuickHands: false);
            Assert.That(adapter.TryFire(101u, Vector3.zero, Vector3.forward, out _), Is.True);
            Assert.That(loadout.ActiveSlot.AmmoInMag, Is.EqualTo(6));

            adapter.TickDriver(0.80f, hasQuickHands: false);
            adapter.BeginOrResumeReload(hasQuickHands: false);
            adapter.TickDriver(0.40f, hasQuickHands: false); // Loads 1 shell (back to 7)
            Assert.That(adapter.IsReloading, Is.True);
            Assert.That(loadout.ActiveSlot.AmmoInMag, Is.EqualTo(7));

            // Fire immediately cancels shell reload and fires
            Assert.That(adapter.TryFire(102u, Vector3.zero, Vector3.forward, out _), Is.True);
            Assert.That(adapter.IsReloading, Is.False);
            Assert.That(loadout.ActiveSlot.AmmoInMag, Is.EqualTo(6));
        }

        [UnityTest]
        public IEnumerator SwarmGrace_HitsCloseRangeZombieAt030m_EvenWithWallBehind()
        {
            var matchGo = new GameObject("TestMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("TestPlayer");
            _spawned.Add(playerGo);
            playerGo.transform.position = Vector3.zero;
            playerGo.AddComponent<CharacterController>();
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var cam = camGo.AddComponent<Camera>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, null);
            var adapter = playerGo.AddComponent<WeaponRuntimeAdapter>();

            // Wall collider overlapping just behind the close-range zombie (z = 0.42m)
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "CloseWall";
            wall.transform.position = new Vector3(0f, 1.6f, 0.55f);
            wall.transform.localScale = new Vector3(4f, 4f, 0.25f);
            _spawned.Add(wall);

            // Zombie hitbox placed at 0.30m in front of camera eye (inside 0.45m Swarm Grace)
            var zombieGo = new GameObject("SwarmZombie");
            zombieGo.transform.position = new Vector3(0f, 0.75f, 0.30f);
            _spawned.Add(zombieGo);
            var bodyCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bodyCube.transform.SetParent(zombieGo.transform, false);
            bodyCube.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            bodyCube.transform.localScale = new Vector3(0.6f, 1.4f, 0.3f);
            var zombie = zombieGo.AddComponent<CoopZombieAgent>();
            bodyCube.AddComponent<CoopZombieHitbox>().Bind(zombie, isHead: false);

            yield return null;

            BalanceCatalog catalog = match.Catalog;
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog, match.Escrow.GetPlayer(match.LocalPlayerId), player);
            player.Initialize(match, catalog);
            zombie.Initialize(
                101,
                ZombieArchetype.Shambler,
                150f,
                catalog.Zombies[ZombieArchetype.Shambler],
                match,
                null,
                playerGo.transform,
                null);

            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            float hpBefore = zombie.CurrentHealth;
            bool fired = adapter.TryFire(1u, camGo.transform.position, Vector3.forward, out CoopWeaponShotResult result);

            Assert.That(fired, Is.True);
            Assert.That(result.HitTier, Is.EqualTo(CoopHitFeedbackTier.Body));
            Assert.That(result.HitZombieEntityId, Is.EqualTo(101));
            Assert.That(zombie.CurrentHealth, Is.LessThan(hpBefore));
        }
    }
}
