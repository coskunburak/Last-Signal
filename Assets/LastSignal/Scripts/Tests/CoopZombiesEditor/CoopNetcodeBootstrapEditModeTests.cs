using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Editor;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
#if LS_HAS_NGO
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
#endif

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopNetcodeBootstrapEditModeTests
    {
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string PrefabsListPath = "Assets/LastSignal/Config/CoopNetworkPrefabsList.asset";
        private const string BootstrapPrefabPath = CoopS019NetcodeBootstrapAuthoringMenu.BootstrapPrefabPath;
        private const string NetPlayerPrefabPath = CoopS019NetcodeBootstrapAuthoringMenu.NetPlayerPrefabPath;
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";

        [Test]
        public void S019_LsHasNgoDefine_IsActiveInRuntimeAndEditorTests()
        {
#if LS_HAS_NGO
            Assert.IsTrue(CoopNetworkBootstrap.IsNgoCompiled, "LS_HAS_NGO must be active in LastSignal.CoopZombies.Runtime.");
            Assert.Pass("LS_HAS_NGO define is active in Runtime and EditorTests.");
#else
            Assert.Fail("LS_HAS_NGO compiler define is NOT active.");
#endif
        }

        [Test]
        public void S019_CoopNetworkBootstrap_MatchesAuthoritativeApiContract()
        {
            Type type = typeof(CoopNetworkBootstrap);
            Assert.IsTrue(typeof(MonoBehaviour).IsAssignableFrom(type));

            MethodInfo solo = type.GetMethod(nameof(CoopNetworkBootstrap.StartSoloLoopback), Type.EmptyTypes);
            MethodInfo host = type.GetMethod(nameof(CoopNetworkBootstrap.StartCoopHost), new[] { typeof(ushort) });
            MethodInfo client = type.GetMethod(nameof(CoopNetworkBootstrap.StartCoopClient), new[] { typeof(string), typeof(ushort) });

            Assert.IsNotNull(solo, "StartSoloLoopback() must exist.");
            Assert.AreEqual(typeof(bool), solo.ReturnType);
            Assert.IsNotNull(host, "StartCoopHost(ushort) must exist.");
            Assert.AreEqual(typeof(bool), host.ReturnType);
            Assert.IsNotNull(client, "StartCoopClient(string, ushort) must exist.");
            Assert.AreEqual(typeof(bool), client.ReturnType);
        }

        [Test]
        public void S019_BootstrapPrefab_ConfiguresNetworkManagerTransportAndApproval()
        {
#if LS_HAS_NGO
            GameObject bootstrapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(bootstrapPrefab, $"Missing bootstrap prefab at {BootstrapPrefabPath}.");
            Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(bootstrapPrefab));

            var nm = bootstrapPrefab.GetComponent<NetworkManager>();
            var utp = bootstrapPrefab.GetComponent<UnityTransport>();
            var boot = bootstrapPrefab.GetComponent<CoopNetworkBootstrap>();

            Assert.IsNotNull(nm, "NetworkManager missing on PF_CoopNetworkBootstrap.");
            Assert.IsNotNull(utp, "UnityTransport missing on PF_CoopNetworkBootstrap.");
            Assert.IsNotNull(boot, "CoopNetworkBootstrap missing on PF_CoopNetworkBootstrap.");

            Assert.AreEqual(utp, nm.NetworkConfig.NetworkTransport, "NetworkManager must reference UnityTransport.");
            Assert.AreEqual(30u, nm.NetworkConfig.TickRate, "NGO TickRate must be locked at 30 Hz.");
            Assert.IsTrue(nm.NetworkConfig.ConnectionApproval, "ConnectionApproval must be enabled.");
            Assert.IsTrue(nm.NetworkConfig.ForceSamePrefabs, "ForceSamePrefabs must be enabled.");
            Assert.IsNotNull(nm.NetworkConfig.PlayerPrefab, "NetworkManager PlayerPrefab must be assigned.");
            Assert.AreEqual(NetPlayerPrefabPath, AssetDatabase.GetAssetPath(nm.NetworkConfig.PlayerPrefab));

            NetworkPrefabsList expectedList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabsListPath);
            Assert.IsNotNull(expectedList, $"Missing NetworkPrefabsList at {PrefabsListPath}.");
            Assert.IsTrue(nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Contains(expectedList));
#else
            Assert.Fail("LS_HAS_NGO is required.");
#endif
        }

        [Test]
        public void S019_NetworkPrefabsList_ContainsAllFourCategoriesWithValidUniqueHashes()
        {
#if LS_HAS_NGO
            NetworkPrefabsList prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabsListPath);
            Assert.IsNotNull(prefabsList, $"Missing NetworkPrefabsList at {PrefabsListPath}.");
            Assert.AreEqual(16, prefabsList.PrefabList.Count,
                "Expected 1 Player + 6 Zombies + 4 Projectiles + 5 PowerUps = 16 network prefabs.");

            var seenHashes = new HashSet<uint>();
            int players = 0;
            int zombies = 0;
            int projectiles = 0;
            int powerUps = 0;

            for (int i = 0; i < prefabsList.PrefabList.Count; i++)
            {
                NetworkPrefab entry = prefabsList.PrefabList[i];
                Assert.IsNotNull(entry);
                Assert.IsNotNull(entry.Prefab);
                Assert.AreEqual(0, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(entry.Prefab));

                var netObj = entry.Prefab.GetComponent<NetworkObject>();
                Assert.IsNotNull(netObj, $"{entry.Prefab.name} missing NetworkObject.");
                uint prefabHash = entry.SourcePrefabGlobalObjectIdHash;
                Assert.AreNotEqual(0u, prefabHash, $"{entry.Prefab.name} must have non-zero GlobalObjectIdHash.");
                Assert.IsTrue(seenHashes.Add(prefabHash), $"Duplicate GlobalObjectIdHash on {entry.Prefab.name}.");

                string prefabAssetPath = AssetDatabase.GetAssetPath(entry.Prefab);
                string prefabYaml = System.IO.File.ReadAllText(prefabAssetPath);
                Assert.IsFalse(
                    System.Text.RegularExpressions.Regex.IsMatch(
                        prefabYaml,
                        @"^\s*GlobalObjectIdHash:\s*0\s*$",
                        System.Text.RegularExpressions.RegexOptions.Multiline),
                    $"{entry.Prefab.name} must persist non-zero GlobalObjectIdHash on disk for standalone builds.");

                var marker = entry.Prefab.GetComponent<CoopNetworkEntityMarker>();
                Assert.IsNotNull(marker, $"{entry.Prefab.name} missing CoopNetworkEntityMarker.");
                Assert.IsNotNull(marker.ThemeCatalog, $"{entry.Prefab.name} marker must bind CoopPolygonThemeCatalog.");
                Assert.IsNotNull(marker.ResolveVisualPrefab(),
                    $"{entry.Prefab.name} ({marker.EntityKey}) must resolve a visual prefab through CoopPolygonThemeCatalog.");

                if (marker.Category == CoopNetworkEntityCategory.Zombie)
                {
                    Assert.IsNull(entry.Prefab.GetComponent<NetworkTransform>(),
                        $"Zombie prefab {entry.Prefab.name} must NOT attach NetworkTransform (531B snapshot contract).");
                    zombies++;
                }
                else if (marker.Category == CoopNetworkEntityCategory.Player)
                {
                    players++;
                }
                else if (marker.Category == CoopNetworkEntityCategory.Projectile)
                {
                    projectiles++;
                }
                else if (marker.Category == CoopNetworkEntityCategory.PowerUp)
                {
                    powerUps++;
                }
            }

            Assert.AreEqual(1, players);
            Assert.AreEqual(6, zombies);
            Assert.AreEqual(4, projectiles);
            Assert.AreEqual(5, powerUps);
#else
            Assert.Fail("LS_HAS_NGO is required.");
#endif
        }

        [Test]
        public void S019_ThemeCatalog_BindsBootstrapAndPlayerPrefabs()
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            Assert.IsNotNull(catalog);
            Assert.IsNotNull(catalog.NetworkBootstrapPrefab);
            Assert.IsNotNull(catalog.NetworkPlayerPrefab);
            Assert.IsNotNull(catalog.ArcBoltPrefab);
        }

        [Test]
        public void S019_ArenaScene_ContainsRootCoopNetworkBootstrapWithZeroMissingScripts()
        {
            Scene prevActive = SceneManager.GetActiveScene();
            Scene arena = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Additive);
            try
            {
                GameObject[] roots = arena.GetRootGameObjects();
                CoopNetworkBootstrap foundBootstrap = null;
                int missingCount = 0;

                for (int i = 0; i < roots.Length; i++)
                {
                    var boot = roots[i].GetComponent<CoopNetworkBootstrap>();
                    if (boot != null)
                        foundBootstrap = boot;

                    Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
                    for (int c = 0; c < children.Length; c++)
                        missingCount += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(children[c].gameObject);
                }

                Assert.IsNotNull(foundBootstrap, $"Root CoopNetworkBootstrap missing in {ArenaScenePath}.");
                Assert.AreEqual(0, missingCount, $"Scene {ArenaScenePath} must have 0 missing scripts.");

                var so = new SerializedObject(foundBootstrap);
                Assert.IsFalse(so.FindProperty("_autoStartOnAwake").boolValue,
                    "Scene CoopNetworkBootstrap must keep _autoStartOnAwake=false so 1P Solo opens zero sockets.");
            }
            finally
            {
                if (prevActive.IsValid() && prevActive != arena)
                    SceneManager.SetActiveScene(prevActive);
                if (arena.IsValid() && arena != prevActive)
                    EditorSceneManager.CloseScene(arena, true);
            }
        }
    }
}
