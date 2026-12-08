using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
#if LS_HAS_NGO
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
#endif

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S019 Editor Authoring &amp; Validation Menu:
    /// Builds 16 NGO NetworkPrefabs (Player, 6 Zombies, 4 Projectiles, 5 PowerUps),
    /// registers them in Assets/LastSignal/Config/CoopNetworkPrefabsList.asset,
    /// builds PF_CoopNetworkBootstrap.prefab (NetworkManager + UnityTransport + CoopNetworkBootstrap),
    /// binds CoopPolygonThemeCatalog.asset, and validates CZ_Arena_AshCreek.unity.
    /// </summary>
    public static class CoopS019NetcodeBootstrapAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/12. Build S019 NGO Bootstrap, NetworkPrefabsList & Validate";
        private const string NetworkPrefabsDir = "Assets/LastSignal/Prefabs/CoopZombies/Network";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string PrefabsListAssetPath = "Assets/LastSignal/Config/CoopNetworkPrefabsList.asset";
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";

        public const string BootstrapPrefabPath = NetworkPrefabsDir + "/PF_CoopNetworkBootstrap.prefab";
        public const string NetPlayerPrefabPath = NetworkPrefabsDir + "/PF_Net_CoopPlayer.prefab";
        public const string ArcBoltVisualPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Equipment/PF_Projectile_ArcBolt.prefab";
        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";

        private readonly struct NetworkEntitySpec
        {
            public readonly string FileName;
            public readonly CoopNetworkEntityCategory Category;
            public readonly string EntityKey;
            public readonly ZombieArchetype Archetype;
            public readonly PowerUpType PowerUp;

            public NetworkEntitySpec(
                string fileName,
                CoopNetworkEntityCategory category,
                string entityKey,
                ZombieArchetype archetype = ZombieArchetype.Shambler,
                PowerUpType powerUp = PowerUpType.MaxAmmo)
            {
                FileName = fileName;
                Category = category;
                EntityKey = entityKey;
                Archetype = archetype;
                PowerUp = powerUp;
            }
        }

        private static readonly NetworkEntitySpec[] EntitySpecs =
        {
            new NetworkEntitySpec("PF_Net_CoopPlayer.prefab", CoopNetworkEntityCategory.Player, "player"),
            new NetworkEntitySpec("PF_Net_Zombie_Shambler.prefab", CoopNetworkEntityCategory.Zombie, "shambler", ZombieArchetype.Shambler),
            new NetworkEntitySpec("PF_Net_Zombie_Runner.prefab", CoopNetworkEntityCategory.Zombie, "runner", ZombieArchetype.Runner),
            new NetworkEntitySpec("PF_Net_Zombie_Howler.prefab", CoopNetworkEntityCategory.Zombie, "howler", ZombieArchetype.Howler),
            new NetworkEntitySpec("PF_Net_Zombie_ArmoredRiot.prefab", CoopNetworkEntityCategory.Zombie, "armored_riot", ZombieArchetype.ArmoredRiot),
            new NetworkEntitySpec("PF_Net_Zombie_Stalker.prefab", CoopNetworkEntityCategory.Zombie, "stalker", ZombieArchetype.Stalker),
            new NetworkEntitySpec("PF_Net_Zombie_SignalHusk.prefab", CoopNetworkEntityCategory.Zombie, "signal_husk", ZombieArchetype.SignalHusk),
            new NetworkEntitySpec("PF_Net_Projectile_FragGrenade.prefab", CoopNetworkEntityCategory.Projectile, "frag_grenade"),
            new NetworkEntitySpec("PF_Net_Projectile_Molotov.prefab", CoopNetworkEntityCategory.Projectile, "molotov"),
            new NetworkEntitySpec("PF_Net_Projectile_NoiseDecoy.prefab", CoopNetworkEntityCategory.Projectile, "noise_decoy"),
            new NetworkEntitySpec("PF_Net_Projectile_ArcBolt.prefab", CoopNetworkEntityCategory.Projectile, "arc_bolt"),
            new NetworkEntitySpec("PF_Net_PowerUp_MaxAmmo.prefab", CoopNetworkEntityCategory.PowerUp, "max_ammo", powerUp: PowerUpType.MaxAmmo),
            new NetworkEntitySpec("PF_Net_PowerUp_DoubleSignal.prefab", CoopNetworkEntityCategory.PowerUp, "double_signal", powerUp: PowerUpType.DoubleSignal),
            new NetworkEntitySpec("PF_Net_PowerUp_InstaDismember.prefab", CoopNetworkEntityCategory.PowerUp, "insta_dismember", powerUp: PowerUpType.InstaDismember),
            new NetworkEntitySpec("PF_Net_PowerUp_Carpenter.prefab", CoopNetworkEntityCategory.PowerUp, "carpenter", powerUp: PowerUpType.Carpenter),
            new NetworkEntitySpec("PF_Net_PowerUp_PowerSurge.prefab", CoopNetworkEntityCategory.PowerUp, "power_surge", powerUp: PowerUpType.PowerSurge)
        };

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS019Assets()
        {
#if !LS_HAS_NGO
            Debug.LogError("[CoopZombies][S019] LS_HAS_NGO is NOT defined! Install com.unity.netcode.gameobjects 2.x first.");
            return;
#else
            int errorCount = 0;
            BuildNetworkBootstrapAndPrefabs();
            ValidateS019Assets(ref errorCount);

            if (errorCount > 0)
                throw new InvalidOperationException($"[CoopZombies][S019] Asset validation finished with {errorCount} error(s).");

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog != null && catalog.NetworkBootstrapPrefab != null)
            {
                Selection.activeObject = catalog.NetworkBootstrapPrefab;
                EditorGUIUtility.PingObject(catalog.NetworkBootstrapPrefab);
            }

            Debug.Log("[CoopZombies][S019] Built & validated LS_HAS_NGO define, 16 NetworkPrefabs in CoopNetworkPrefabsList.asset, PF_CoopNetworkBootstrap.prefab, and CoopPolygonThemeCatalog bindings cleanly.");
#endif
        }

        [MenuItem("Last Signal/Coop Zombies/13. Validate S019 Assets & Arena Scene")]
        public static void ValidateS019Full()
        {
#if !LS_HAS_NGO
            throw new InvalidOperationException("[CoopZombies][S019] LS_HAS_NGO is NOT defined!");
#else
            int errorCount = 0;
            ValidateS019Assets(ref errorCount);
            ValidateArenaScene(ref errorCount);

            if (errorCount > 0)
                throw new InvalidOperationException($"[CoopZombies][S019] Full asset + scene validation finished with {errorCount} error(s).");

            Debug.Log("[CoopZombies][S019] Full S019 validation PASS: LS_HAS_NGO, 16 NetworkPrefabs, PF_CoopNetworkBootstrap.prefab, CoopPolygonThemeCatalog, and CZ_Arena_AshCreek.unity (root CoopNetworkBootstrap, 0 missing scripts).");
#endif
        }

        public static void BuildNetworkBootstrapAndPrefabs()
        {
#if !LS_HAS_NGO
            Debug.LogWarning("[CoopZombies][S019] Skipping NGO prefab authoring because LS_HAS_NGO is not defined.");
            return;
#else
            EnsureFolder("Assets/LastSignal");
            EnsureFolder("Assets/LastSignal/Config");
            EnsureFolder("Assets/LastSignal/Prefabs");
            EnsureFolder("Assets/LastSignal/Prefabs/CoopZombies");
            EnsureFolder("Assets/LastSignal/Prefabs/CoopZombies/Equipment");
            EnsureFolder("Assets/LastSignal/Art");
            EnsureFolder("Assets/LastSignal/Art/LowPolyArena");
            EnsureFolder(MaterialsDir);
            EnsureFolder(NetworkPrefabsDir);

            CoopPolygonThemeCatalog catalog = LoadOrCreateThemeCatalog();
            if (catalog.ArcBoltPrefab == null)
            {
                catalog.ArcBoltPrefab = CreateOrUpdateArcBoltVisualPrefab(catalog);
                EditorUtility.SetDirty(catalog);
            }

            var createdPrefabs = new List<GameObject>(EntitySpecs.Length);
            GameObject playerPrefab = null;

            for (int i = 0; i < EntitySpecs.Length; i++)
            {
                NetworkEntitySpec spec = EntitySpecs[i];
                string prefabPath = NetworkPrefabsDir + "/" + spec.FileName;
                GameObject saved = CreateOrUpdateNetworkEntityPrefab(prefabPath, spec, catalog);
                createdPrefabs.Add(saved);
                if (spec.Category == CoopNetworkEntityCategory.Player)
                    playerPrefab = saved;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Ensure every saved prefab computes and persists a valid non-zero GlobalObjectIdHash
            for (int i = 0; i < EntitySpecs.Length; i++)
            {
                string prefabPath = NetworkPrefabsDir + "/" + EntitySpecs[i].FileName;
                EnsurePrefabGlobalObjectIdHash(prefabPath);
                createdPrefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                if (EntitySpecs[i].Category == CoopNetworkEntityCategory.Player)
                    playerPrefab = createdPrefabs[i];
            }

            NetworkPrefabsList prefabsList = LoadOrCreatePrefabsList();
            var soList = new SerializedObject(prefabsList);
            SerializedProperty listProp = soList.FindProperty("List");
            if (listProp != null)
            {
                listProp.ClearArray();
                for (int i = 0; i < createdPrefabs.Count; i++)
                {
                    listProp.InsertArrayElementAtIndex(i);
                    SerializedProperty elem = listProp.GetArrayElementAtIndex(i);
                    elem.FindPropertyRelative("Override").enumValueIndex = (int)NetworkPrefabOverride.None;
                    elem.FindPropertyRelative("Prefab").objectReferenceValue = createdPrefabs[i];
                    elem.FindPropertyRelative("SourcePrefabToOverride").objectReferenceValue = null;
                    elem.FindPropertyRelative("SourceHashToOverride").uintValue = 0u;
                    elem.FindPropertyRelative("OverridingTargetPrefab").objectReferenceValue = null;
                }
                soList.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(prefabsList);

            GameObject bootstrapPrefab = CreateOrUpdateBootstrapPrefab(catalog, prefabsList, playerPrefab);

            catalog.NetworkBootstrapPrefab = bootstrapPrefab;
            catalog.NetworkPlayerPrefab = playerPrefab;
            EditorUtility.SetDirty(catalog);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
#endif
        }

#if LS_HAS_NGO
        private static GameObject CreateOrUpdateNetworkEntityPrefab(
            string prefabPath,
            NetworkEntitySpec spec,
            CoopPolygonThemeCatalog catalog)
        {
            string goName = System.IO.Path.GetFileNameWithoutExtension(spec.FileName);
            var root = new GameObject(goName);
            try
            {
                root.AddComponent<NetworkObject>();
                var marker = root.AddComponent<CoopNetworkEntityMarker>();
                marker.Configure(spec.Category, spec.EntityKey, catalog, spec.Archetype, spec.PowerUp);
                if (spec.Category == CoopNetworkEntityCategory.Player)
                {
                    root.AddComponent<CoopNgoRpcDispatcher>();
                    root.AddComponent<CoopEconomyNetworkAdapter>();
                    root.AddComponent<CoopStationNetworkState>();
                    root.AddComponent<CoopReviveNetworkController>();
                    root.AddComponent<CoopSessionResilienceController>();
                }

                return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void EnsurePrefabGlobalObjectIdHash(string prefabPath)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
                return;

            NetworkObject netObj = prefab.GetComponent<NetworkObject>();
            if (netObj == null)
                return;

            bool diskHasZeroHash = System.IO.File.Exists(prefabPath) &&
                System.Text.RegularExpressions.Regex.IsMatch(
                    System.IO.File.ReadAllText(prefabPath),
                    @"^\s*GlobalObjectIdHash:\s*0\s*$",
                    System.Text.RegularExpressions.RegexOptions.Multiline);

            if (netObj.PrefabIdHash != 0u && diskHasZeroHash)
            {
                EditorUtility.SetDirty(netObj);
                EditorUtility.SetDirty(prefab);
                PrefabUtility.SavePrefabAsset(prefab);
            }
        }

        private static GameObject CreateOrUpdateArcBoltVisualPrefab(CoopPolygonThemeCatalog catalog)
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(ArcBoltVisualPrefabPath);
            if (existing != null)
                return existing;

            string matPath = MaterialsDir + "/LP_ArcBolt.mat";
            Material arcMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (arcMat == null)
            {
                Color cyan = catalog != null ? catalog.PowerActiveCyanColor : new Color(0.22f, 0.74f, 0.97f, 1f);
                arcMat = catalog != null
                    ? catalog.CreateRuntimeLitMaterial(cyan, 0.35f, cyan * 1.4f)
                    : new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(arcMat, matPath);
            }

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "PF_Projectile_ArcBolt";
            try
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null)
                    Object.DestroyImmediate(col);
                go.transform.localScale = new Vector3(0.08f, 0.24f, 0.08f);
                go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                Renderer rend = go.GetComponent<Renderer>();
                if (rend != null && arcMat != null)
                    rend.sharedMaterial = arcMat;

                return PrefabUtility.SaveAsPrefabAsset(go, ArcBoltVisualPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static NetworkPrefabsList LoadOrCreatePrefabsList()
        {
            NetworkPrefabsList existing = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabsListAssetPath);
            if (existing != null)
                return existing;

            var created = ScriptableObject.CreateInstance<NetworkPrefabsList>();
            AssetDatabase.CreateAsset(created, PrefabsListAssetPath);
            return created;
        }

        private static GameObject CreateOrUpdateBootstrapPrefab(
            CoopPolygonThemeCatalog catalog,
            NetworkPrefabsList prefabsList,
            GameObject playerPrefab)
        {
            var root = new GameObject("CoopNetworkBootstrap");
            try
            {
                var bootstrap = root.AddComponent<CoopNetworkBootstrap>();
                var networkManager = root.AddComponent<NetworkManager>();
                var transport = root.AddComponent<UnityTransport>();

                transport.SetConnectionData(true, "127.0.0.1", 7777, "0.0.0.0");

                networkManager.RunInBackground = true;
                networkManager.NetworkConfig = new NetworkConfig
                {
                    ProtocolVersion = CoopConnectionApprovalCodec.CurrentProtocolVersion,
                    NetworkTransport = transport,
                    PlayerPrefab = playerPrefab,
                    TickRate = 30u,
                    ConnectionApproval = true,
                    ForceSamePrefabs = true,
                    EnableSceneManagement = true,
                    AutoSpawnPlayerPrefabClientSide = true
                };
                networkManager.NetworkConfig.Prefabs.NetworkPrefabsLists = new List<NetworkPrefabsList> { prefabsList };

                bootstrap.ConfigureAuthoringReferences(
                    catalog,
                    networkManager,
                    transport,
                    prefabsList,
                    playerPrefab,
                    autoStartOnAwake: false,
                    registerAsSingleton: true);

                return PrefabUtility.SaveAsPrefabAsset(root, BootstrapPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void ValidateS019Assets(ref int errorCount)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
            {
                Debug.LogError($"[CoopZombies][S019] Missing theme catalog at {ThemeCatalogPath}.");
                errorCount++;
            }
            else
            {
                if (catalog.NetworkBootstrapPrefab == null)
                {
                    Debug.LogError("[CoopZombies][S019] CoopPolygonThemeCatalog.NetworkBootstrapPrefab is null.");
                    errorCount++;
                }
                if (catalog.NetworkPlayerPrefab == null)
                {
                    Debug.LogError("[CoopZombies][S019] CoopPolygonThemeCatalog.NetworkPlayerPrefab is null.");
                    errorCount++;
                }
            }

            NetworkPrefabsList prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(PrefabsListAssetPath);
            if (prefabsList == null)
            {
                Debug.LogError($"[CoopZombies][S019] Missing CoopNetworkPrefabsList at {PrefabsListAssetPath}.");
                errorCount++;
            }
            else
            {
                if (prefabsList.PrefabList.Count != EntitySpecs.Length)
                {
                    Debug.LogError($"[CoopZombies][S019] Expected {EntitySpecs.Length} prefabs in CoopNetworkPrefabsList, found {prefabsList.PrefabList.Count}.");
                    errorCount++;
                }

                var seenHashes = new HashSet<uint>();
                for (int i = 0; i < prefabsList.PrefabList.Count; i++)
                {
                    NetworkPrefab entry = prefabsList.PrefabList[i];
                    if (entry == null || entry.Prefab == null)
                    {
                        Debug.LogError($"[CoopZombies][S019] Null prefab entry at index {i}.");
                        errorCount++;
                        continue;
                    }

                    int missing = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(entry.Prefab);
                    if (missing > 0)
                    {
                        Debug.LogError($"[CoopZombies][S019] Prefab {entry.Prefab.name} has {missing} missing script(s).");
                        errorCount++;
                    }

                    NetworkObject netObj = entry.Prefab.GetComponent<NetworkObject>();
                    if (netObj == null)
                    {
                        Debug.LogError($"[CoopZombies][S019] Prefab {entry.Prefab.name} missing NetworkObject.");
                        errorCount++;
                    }
                    else
                    {
                        uint prefabHash = entry.SourcePrefabGlobalObjectIdHash;
                        if (prefabHash == 0u || !seenHashes.Add(prefabHash))
                        {
                            Debug.LogError($"[CoopZombies][S019] Prefab {entry.Prefab.name} has zero or duplicate GlobalObjectIdHash ({prefabHash}).");
                            errorCount++;
                        }

                        string entryAssetPath = AssetDatabase.GetAssetPath(entry.Prefab);
                        if (System.IO.File.Exists(entryAssetPath) &&
                            System.Text.RegularExpressions.Regex.IsMatch(
                                System.IO.File.ReadAllText(entryAssetPath),
                                @"^\s*GlobalObjectIdHash:\s*0\s*$",
                                System.Text.RegularExpressions.RegexOptions.Multiline))
                        {
                            Debug.LogError($"[CoopZombies][S019] Prefab {entry.Prefab.name} still persists GlobalObjectIdHash: 0 on disk.");
                            errorCount++;
                        }
                    }

                    CoopNetworkEntityMarker marker = entry.Prefab.GetComponent<CoopNetworkEntityMarker>();
                    if (marker == null || marker.ThemeCatalog == null)
                    {
                        Debug.LogError($"[CoopZombies][S019] Prefab {entry.Prefab.name} missing CoopNetworkEntityMarker or ThemeCatalog link.");
                        errorCount++;
                    }
                    else if (marker.Category == CoopNetworkEntityCategory.Player)
                    {
                        if (entry.Prefab.GetComponent<CoopStationNetworkState>() == null)
                        {
                            Debug.LogError($"[CoopZombies][S019] Player prefab {entry.Prefab.name} missing CoopStationNetworkState.");
                            errorCount++;
                        }
                        if (entry.Prefab.GetComponent<CoopReviveNetworkController>() == null)
                        {
                            Debug.LogError($"[CoopZombies][S028] Player prefab {entry.Prefab.name} missing CoopReviveNetworkController.");
                            errorCount++;
                        }
                        if (entry.Prefab.GetComponent<CoopSessionResilienceController>() == null)
                        {
                            Debug.LogError($"[CoopZombies][S029] Player prefab {entry.Prefab.name} missing CoopSessionResilienceController.");
                            errorCount++;
                        }
                    }
                }
            }

            GameObject bootstrapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            if (bootstrapPrefab == null)
            {
                Debug.LogError($"[CoopZombies][S019] Missing bootstrap prefab at {BootstrapPrefabPath}.");
                errorCount++;
            }
            else
            {
                if (GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(bootstrapPrefab) > 0)
                {
                    Debug.LogError("[CoopZombies][S019] PF_CoopNetworkBootstrap has missing scripts.");
                    errorCount++;
                }

                NetworkManager nm = bootstrapPrefab.GetComponent<NetworkManager>();
                UnityTransport utp = bootstrapPrefab.GetComponent<UnityTransport>();
                CoopNetworkBootstrap boot = bootstrapPrefab.GetComponent<CoopNetworkBootstrap>();
                if (nm == null || utp == null || boot == null)
                {
                    Debug.LogError("[CoopZombies][S019] PF_CoopNetworkBootstrap missing NetworkManager, UnityTransport, or CoopNetworkBootstrap.");
                    errorCount++;
                }
                else
                {
                    if (!nm.NetworkConfig.ConnectionApproval)
                    {
                        Debug.LogError("[CoopZombies][S019] PF_CoopNetworkBootstrap must enable ConnectionApproval.");
                        errorCount++;
                    }
                    if (nm.NetworkConfig.TickRate != 30u)
                    {
                        Debug.LogError($"[CoopZombies][S019] Expected TickRate 30, got {nm.NetworkConfig.TickRate}.");
                        errorCount++;
                    }
                    if (nm.NetworkConfig.NetworkTransport == null || nm.NetworkConfig.PlayerPrefab == null)
                    {
                        Debug.LogError("[CoopZombies][S019] PF_CoopNetworkBootstrap NetworkTransport or PlayerPrefab is null.");
                        errorCount++;
                    }
                    if (nm.NetworkConfig.Prefabs.NetworkPrefabsLists == null || nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Count == 0)
                    {
                        Debug.LogError("[CoopZombies][S019] PF_CoopNetworkBootstrap NetworkPrefabsLists is empty.");
                        errorCount++;
                    }
                }
            }
        }

        private static void ValidateArenaScene(ref int errorCount)
        {
            if (!System.IO.File.Exists(ArenaScenePath))
            {
                Debug.LogError($"[CoopZombies][S019] Missing arena scene at {ArenaScenePath}.");
                errorCount++;
                return;
            }

            Scene prevActive = SceneManager.GetActiveScene();
            Scene arenaScene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Additive);
            try
            {
                GameObject[] roots = arenaScene.GetRootGameObjects();
                CoopNetworkBootstrap sceneBootstrap = null;
                int sceneMissingScripts = 0;

                for (int i = 0; i < roots.Length; i++)
                {
                    CoopNetworkBootstrap rootBoot = roots[i].GetComponent<CoopNetworkBootstrap>();
                    if (rootBoot != null)
                        sceneBootstrap = rootBoot;

                    Transform[] allTransforms = roots[i].GetComponentsInChildren<Transform>(true);
                    for (int t = 0; t < allTransforms.Length; t++)
                        sceneMissingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(allTransforms[t].gameObject);
                }

                if (sceneBootstrap == null)
                {
                    Debug.LogError($"[CoopZombies][S019] Root CoopNetworkBootstrap not found in {ArenaScenePath}.");
                    errorCount++;
                }
                if (sceneMissingScripts > 0)
                {
                    Debug.LogError($"[CoopZombies][S019] Found {sceneMissingScripts} missing script(s) in {ArenaScenePath}.");
                    errorCount++;
                }
            }
            finally
            {
                if (prevActive.IsValid() && prevActive != arenaScene)
                    SceneManager.SetActiveScene(prevActive);
                if (arenaScene.IsValid() && arenaScene != prevActive)
                    EditorSceneManager.CloseScene(arenaScene, true);
            }
        }
#endif

        private static CoopPolygonThemeCatalog LoadOrCreateThemeCatalog()
        {
            CoopPolygonThemeCatalog existing = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (existing != null)
                return existing;

            var created = ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>();
            AssetDatabase.CreateAsset(created, ThemeCatalogPath);
            return created;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
