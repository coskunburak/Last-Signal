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
    public sealed class CoopWeaponBridgePlayModeTests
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
        public IEnumerator WeaponRuntimeAdapter_EquipsAllSevenCatalogWeapons_AndEnforcesSwapCooldown()
        {
            var matchGo = new GameObject("TestMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("TestPlayer");
            _spawned.Add(playerGo);
            playerGo.AddComponent<CharacterController>();
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            var cam = camGo.AddComponent<Camera>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, null);
            var adapter = playerGo.AddComponent<WeaponRuntimeAdapter>();

            yield return null;

            BalanceCatalog catalog = match.Catalog;
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog, match.Escrow.GetPlayer(match.LocalPlayerId), player);
            player.Initialize(match, catalog);

            ICoopWeaponDriver driver = adapter;
            string[] allWeaponIds =
            {
                "wpn_m9_9mm",
                "wpn_357_revolver",
                "wpn_compact_45",
                "wpn_m870_pump",
                "wpn_ar556_carbine",
                "wpn_mk14_scout",
                "wpn_arc_disruptor"
            };

            for (int i = 0; i < allWeaponIds.Length; i++)
            {
                var id = new WeaponId(allWeaponIds[i]);
                driver.EquipWeapon(id, OverclockTier.Tier0, AmmoModType.None, 0);
                Assert.That(driver.ActiveWeaponId, Is.EqualTo(id));
            }

            // Swap cooldown check on CoopPlayerController
            Assert.That(player.Loadout.EquipOrBuyWeapon(catalog.Weapons[new WeaponId("wpn_ar556_carbine")], out _), Is.False);
            Assert.That(player.CanSwapWeapon, Is.True);
            Assert.That(player.TrySwitchSlot(0), Is.True);
            Assert.That(player.CanSwapWeapon, Is.False);
            Assert.That(player.TrySwitchSlot(1), Is.False, "Swap cooldown must block immediate second swap.");
        }
    }
}
