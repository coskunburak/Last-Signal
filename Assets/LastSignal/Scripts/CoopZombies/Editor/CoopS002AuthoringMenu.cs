using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// One-click Unity Editor authoring menu for S002 Netcode Spike (D-002),
    /// Arena-Town Art Benchmark (D-001), and read-only ThirdParty reference auditing.
    /// </summary>
    public static class CoopS002AuthoringMenu
    {
        private const string MenuRoot = "Last Signal/Coop v2 (S002)/";
        private const string ValidationScenesDir = "Assets/LastSignal/Scenes/Validation";
        private const string BenchmarkMatDir = "Assets/LastSignal/Art/S002Benchmark/Materials";

        [MenuItem(MenuRoot + "1. Create Netcode Spike Scene (40Z + 100ms)")]
        public static void CreateNetcodeSpikeScene()
        {
            EnsureFolder(ValidationScenesDir);
            EnsureFolder(BenchmarkMatDir);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Ground 140x140m arena
            Material groundMat = GetOrCreateUrpLitMaterial("SpikeFloor", new Color(0.165f, 0.212f, 0.196f), 0.2f);
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "ArenaGround_140m";
            floor.transform.localScale = new Vector3(14f, 1f, 14f);
            floor.GetComponent<Renderer>().sharedMaterial = groundMat;

            // Directional lighting
            var sunGo = new GameObject("DirectionalLight");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.85f;
            sun.color = new Color(0.76f, 0.84f, 0.92f);
            sunGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

            // Overhead tactical camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.10f, 0.11f);
            camGo.transform.position = new Vector3(0f, 24f, -30f);
            camGo.transform.LookAt(Vector3.zero);

            // Netcode Spike Harness
            var spikeGo = new GameObject("CoopNetcodeSpikeHarness");
            spikeGo.AddComponent<CoopNetcodeSpikeHarness>();

            string scenePath = ValidationScenesDir + "/CZ_S002_NetcodeSpike.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[S002] Created Netcode Spike scene: " + scenePath + " — Press Play to inspect wire KB/s and lag interpolation.");
        }

        [MenuItem(MenuRoot + "2. Create Art Benchmark Scene (40Z + 4 Flashlights)")]
        public static void CreateArtBenchmarkScene()
        {
            EnsureFolder(ValidationScenesDir);
            EnsureFolder(BenchmarkMatDir);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Cold desaturated Arena-Town palette (REQ-ART-002)
            Material asphaltMat = GetOrCreateUrpLitMaterial("Bench_Asphalt", new Color(0.165f, 0.212f, 0.196f), 0.35f);
            Material woodMat = GetOrCreateUrpLitMaterial("Bench_Wood", new Color(0.306f, 0.251f, 0.208f), 0.15f);
            Material metalMat = GetOrCreateUrpLitMaterial("Bench_Metal", new Color(0.263f, 0.286f, 0.282f), 0.55f);
            Material rustMat = GetOrCreateUrpLitMaterial("Bench_Rust", new Color(0.620f, 0.243f, 0.133f), 0.25f);
            Material zombieBodyMat = GetOrCreateUrpLitMaterial("Bench_Zombie", new Color(0.32f, 0.34f, 0.30f), 0.2f);

            // Street & Courtyard floor
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "AshCreek_KitingCourtyard";
            floor.transform.localScale = new Vector3(14f, 1f, 14f);
            floor.GetComponent<Renderer>().sharedMaterial = asphaltMat;

            // Two representative buildings forming street + kiting corridor (>= 10m wide)
            BuildSimpleBuilding("NorthMarket_Shell", new Vector3(-11f, 0f, 4f), new Vector3(9f, 4.5f, 14f), woodMat, metalMat);
            BuildSimpleBuilding("SouthGarage_Shell", new Vector3(11f, 0f, -2f), new Vector3(10f, 4.2f, 12f), metalMat, rustMat);

            // Moonlight
            var moonGo = new GameObject("MoonDirectionalLight");
            var moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.58f, 0.68f, 0.80f);
            moon.intensity = 0.16f;
            moon.shadows = LightShadows.Soft;
            moonGo.transform.rotation = Quaternion.Euler(38f, -45f, 0f);

            // 4 Dynamic Player Flashlights
            var flashlights = new Light[4];
            Vector3[] playerPos =
            {
                new Vector3(-1.5f, 1.65f, -12f),
                new Vector3(1.5f, 1.65f, -12.5f),
                new Vector3(-3.0f, 1.65f, -10.5f),
                new Vector3(3.0f, 1.65f, -10.0f)
            };
            for (int i = 0; i < 4; i++)
            {
                var flGo = new GameObject($"PlayerFlashlight_{i + 1}");
                flGo.transform.position = playerPos[i];
                flGo.transform.LookAt(new Vector3(i * 1.2f - 1.8f, 1.0f, 4f));
                var spot = flGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.range = 28f;
                spot.spotAngle = 48f;
                spot.intensity = 22f;
                spot.color = new Color(0.95f, 0.96f, 0.90f);
                spot.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
                flashlights[i] = spot;
            }

            // 2 Facility Floodlights (Power On mode)
            var floodlights = new Light[2];
            Vector3[] floodPos = { new Vector3(-6f, 6.5f, 2f), new Vector3(6f, 6.5f, 2f) };
            for (int i = 0; i < 2; i++)
            {
                var flGo = new GameObject($"FacilityFloodlight_{i + 1}");
                flGo.transform.position = floodPos[i];
                flGo.transform.LookAt(new Vector3(0f, 0f, 2f));
                var spot = flGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.range = 36f;
                spot.spotAngle = 82f;
                spot.intensity = 34f;
                spot.color = new Color(0.84f, 0.92f, 1.0f);
                spot.enabled = false;
                floodlights[i] = spot;
            }

            // 2 Emergency Amber Generator/Door Signifiers (#D99B26)
            var ambers = new Light[2];
            Vector3[] amberPos = { new Vector3(-6.2f, 2.8f, 4f), new Vector3(5.8f, 2.8f, -2f) };
            for (int i = 0; i < 2; i++)
            {
                var aGo = new GameObject($"EmergencyAmber_{i + 1}");
                aGo.transform.position = amberPos[i];
                var pt = aGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.range = 6f;
                pt.intensity = 1.6f;
                pt.color = new Color(0.851f, 0.608f, 0.149f);
                ambers[i] = pt;
            }

            // 40-Zombie Crowd Stress Group (uses CoopPolygonThemeCatalog ShamblerPrefab if assigned, else Low-Poly URP proxies)
            CoopPolygonThemeCatalog themeCatalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>("Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            GameObject zombiePrefab = themeCatalog != null ? themeCatalog.ShamblerPrefab : null;
            var crowdRoot = new GameObject("ZombieCrowd_40");
            for (int i = 0; i < 40; i++)
            {
                int col = i % 8;
                int row = i / 8;
                Vector3 zPos = new Vector3((col - 3.5f) * 1.45f, 0f, 1f + row * 1.85f);
                GameObject zGo;
                if (zombiePrefab != null)
                {
                    zGo = (GameObject)PrefabUtility.InstantiatePrefab(zombiePrefab);
                    zGo.transform.position = zPos;
                    zGo.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                }
                else
                {
                    zGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    zGo.transform.position = zPos + Vector3.up * 0.9f;
                    zGo.GetComponent<Renderer>().sharedMaterial = zombieBodyMat;
                }
                zGo.name = $"BenchZombie_{i + 1:00}";
                zGo.transform.SetParent(crowdRoot.transform, true);
            }

            // Rain Particle System
            var rainGo = new GameObject("BenchRain");
            rainGo.transform.position = new Vector3(0f, 14f, 0f);
            var ps = rainGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = 1.1f;
            main.startSpeed = 18f;
            main.startSize = 0.04f;
            main.startColor = new Color(0.75f, 0.82f, 0.86f, 0.35f);
            main.maxParticles = 2500;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(36f, 0.5f, 36f);
            rainGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            // FPS Benchmark Camera
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.08f, 0.09f);
            camGo.transform.position = new Vector3(0f, 2.2f, -12.5f);
            camGo.transform.LookAt(new Vector3(0f, 1.3f, 4f));

            var ctrlGo = new GameObject("ArtBenchmarkController");
            var ctrl = ctrlGo.AddComponent<ArtBenchmarkController>();
            ctrl.Configure(moon, flashlights, floodlights, ambers, crowdRoot, ps);

            string scenePath = ValidationScenesDir + "/CZ_S002_ArtBenchmark.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[S002] Created Art Benchmark scene: " + scenePath + " — Press Play and use F1/F2/F3/F4/F5.");
        }

        [MenuItem(MenuRoot + "3. Audit ThirdParty Pruning References (Read-Only)")]
        public static void AuditThirdPartyPruningReferences()
        {
            string[] pruneTargets =
            {
                "Assets/ThirdParty/Vehicles",
                "Assets/ThirdParty/Environments/TT3D",
                "Assets/ThirdParty/Environments/HolotnaMountainURP",
                "Assets/ThirdParty/Unity-Tree-Chopping-Simulation-main",
                "Assets/ThirdParty/TreeChopping-main",
                "Assets/ThirdParty/fir_tree_01_4k.blend (1)",
                "Assets/ThirdParty/forrest_ground_03_4k.blend",
                "Assets/ThirdParty/asphalt_02_4k.blend",
                "Assets/ThirdParty/tree_stump_01_4k.blend",
                "Assets/ThirdParty/fern_02_4k.blend",
                "Assets/ThirdParty/wooden_planks_4k.blend.zip"
            };

            string[] sceneGuids = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/LastSignal" });
            var hits = new List<string>();

            foreach (string guid in sceneGuids)
            {
                string scenePath = AssetDatabase.GUIDToAssetPath(guid);
                string[] deps = AssetDatabase.GetDependencies(scenePath, true);
                for (int i = 0; i < deps.Length; i++)
                {
                    for (int j = 0; j < pruneTargets.Length; j++)
                    {
                        if (deps[i].StartsWith(pruneTargets[j], StringComparison.OrdinalIgnoreCase))
                            hits.Add($"{scenePath} -> {deps[i]}");
                    }
                }
            }

            string outDir = Path.Combine(Application.dataPath, "..", "Docs", "Implementation", "S002-CoopV2");
            Directory.CreateDirectory(outDir);
            string outFile = Path.Combine(outDir, "thirdparty_ref_audit.json");

            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append($"  \"timestampUtc\": \"{DateTime.UtcNow:O}\",\n");
            sb.Append($"  \"productionScenesScanned\": {sceneGuids.Length},\n");
            sb.Append($"  \"pruneDependencyHitCount\": {hits.Count},\n");
            sb.Append("  \"hits\": [\n");
            for (int i = 0; i < hits.Count; i++)
            {
                string esc = hits[i].Replace("\\", "/").Replace("\"", "\\\"");
                sb.Append($"    \"{esc}\"{(i + 1 < hits.Count ? "," : "")}\n");
            }
            sb.Append("  ]\n}\n");

            File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8);
            Debug.Log($"[S002] ThirdParty Pruning Reference Audit complete ({hits.Count} hits across {sceneGuids.Length} production scenes) -> {outFile}");
        }

        private static void BuildSimpleBuilding(string name, Vector3 center, Vector3 size, Material wallMat, Material trimMat)
        {
            var root = new GameObject(name);
            root.transform.position = center;

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Structure";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);
            body.transform.localScale = size;
            body.GetComponent<Renderer>().sharedMaterial = wallMat;

            var roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.name = "RoofOverhang";
            roof.transform.SetParent(root.transform, false);
            roof.transform.localPosition = new Vector3(0f, size.y + 0.18f, 0f);
            roof.transform.localScale = new Vector3(size.x + 0.6f, 0.35f, size.z + 0.6f);
            roof.GetComponent<Renderer>().sharedMaterial = trimMat;
        }

        private static Material GetOrCreateUrpLitMaterial(string matName, Color baseColor, float smoothness)
        {
            string matPath = $"{BenchmarkMatDir}/{matName}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = GraphicsSettings.defaultRenderPipeline != null ? GraphicsSettings.defaultRenderPipeline.defaultShader : Shader.Find("Standard");
            var mat = new Material(shader);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, matPath);
            return mat;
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
