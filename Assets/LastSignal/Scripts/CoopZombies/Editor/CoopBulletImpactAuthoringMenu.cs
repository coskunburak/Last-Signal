using System;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Sprint F2-S03 + S058 Authoring Menu:
    /// Generates 5 deterministic 512x512 2x2 bullet impact atlas triplets (Albedo, Normal, Mask),
    /// 5 URP 17.5 DBuffer Decal materials under Assets/LastSignal/Resources/VFX/Ballistics/,
    /// and wires live Ash Creek ballistics bootstrap & courtyard fracture/ricochet targets.
    /// </summary>
    public static class CoopBulletImpactAuthoringMenu
    {
        public const string MenuPath = "Last Signal/Coop Zombies/22. Build Recessed Bullet Impact Atlases & DBuffer Materials";
        public const string BindAudioMenuPath = "Last Signal/Coop Zombies/23. Bind Surface Impact Audio Clips to CoopAudioCatalog";
        public const string WireAshCreekMenuPath = "Last Signal/Coop Zombies/24. Wire Live Ash Creek Ballistics Bootstrap & Physics Targets";
        public const string RemoveTargetsMenuPath = "Last Signal/Coop Zombies/25. Remove Ash Creek Ballistics Physics Targets";
        public const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";
        public const string TargetsRootName = "Environment_BallisticsPhysicsTargets";
        public const string BunkerConcreteMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_BunkerConcrete.mat";
        public const string PlankWoodMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_PlankWood.mat";
        public const string MetalMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_Metal.mat";
        public const string GlassMatAssetPath = "Assets/LastSignal/Resources/VFX/Ballistics/M_LS_FracturableGlass.mat";
        public const string AudioCatalogAssetPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        public const string CombatFeedbackAudioDir = "Assets/LastSignal/Audio/CombatFeedback";
        public const string OutputDir = "Assets/LastSignal/Resources/VFX/Ballistics";
        public const int AtlasSize = 512;
        public const int TileSize = 256;
        public const int TileBorderPixels = 6;

        private enum SurfaceAtlasKind
        {
            Concrete,
            Metal,
            Wood,
            Special,
            Glass
        }

        private struct PixelSample
        {
            public float Height;
            public Color Albedo;
            public float Smoothness;
            public float EmissiveMask;
            public float CavityAO;
        }

        [MenuItem(MenuPath)]
        public static void BuildBulletImpactAtlasesAndMaterials()
        {
            Directory.CreateDirectory(OutputDir);

            GenerateAtlasTriplet(SurfaceAtlasKind.Concrete, "Concrete");
            GenerateAtlasTriplet(SurfaceAtlasKind.Metal, "Metal");
            GenerateAtlasTriplet(SurfaceAtlasKind.Wood, "Wood");
            GenerateAtlasTriplet(SurfaceAtlasKind.Special, "Special");
            GenerateAtlasTriplet(SurfaceAtlasKind.Glass, "Glass");

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Shader shader = Shader.Find(CoopBulletImpactAssetLibrary.BulletImpactShaderName);
            if (shader == null)
            {
                Debug.LogError($"[F2-S03] Shader '{CoopBulletImpactAssetLibrary.BulletImpactShaderName}' not found.");
                return;
            }

            CreateOrUpdateMaterial(
                shader,
                "M_LS_BulletImpact_Concrete",
                "Concrete",
                new Color(1.0f, 1.0f, 1.0f, 1.0f),
                normalStrength: 1.85f,
                smoothnessMin: 0.08f,
                smoothnessMax: 0.24f,
                heatGlowColor: new Color(2.6f, 0.90f, 0.22f, 1f),
                drawOrder: 10);

            CreateOrUpdateMaterial(
                shader,
                "M_LS_BulletImpact_Metal",
                "Metal",
                new Color(1.0f, 1.0f, 1.0f, 1.0f),
                normalStrength: 1.85f,
                smoothnessMin: 0.16f,
                smoothnessMax: 0.88f,
                heatGlowColor: new Color(3.2f, 1.05f, 0.25f, 1f),
                drawOrder: 10);

            CreateOrUpdateMaterial(
                shader,
                "M_LS_BulletImpact_Wood",
                "Wood",
                new Color(1.0f, 1.0f, 1.0f, 1.0f),
                normalStrength: 1.85f,
                smoothnessMin: 0.08f,
                smoothnessMax: 0.22f,
                heatGlowColor: new Color(2.4f, 0.75f, 0.18f, 1f),
                drawOrder: 10);

            CreateOrUpdateMaterial(
                shader,
                "M_LS_BulletImpact_SpecialBlast",
                "Special",
                new Color(1.0f, 1.0f, 1.0f, 1.0f),
                normalStrength: 2.00f,
                smoothnessMin: 0.10f,
                smoothnessMax: 0.72f,
                heatGlowColor: new Color(0.55f, 2.25f, 3.40f, 1f),
                drawOrder: 10);

            CreateOrUpdateMaterial(
                shader,
                "M_LS_BulletImpact_GlassCrack",
                "Glass",
                new Color(1.0f, 1.0f, 1.0f, 1.0f),
                normalStrength: 1.50f,
                smoothnessMin: 0.75f,
                smoothnessMax: 0.95f,
                heatGlowColor: new Color(1.8f, 1.4f, 0.9f, 1f),
                drawOrder: 10);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[F2-S03] Generated 5x3 (15) 512x512 bullet impact atlases and 5 URP DBuffer materials.");
        }

        [MenuItem(BindAudioMenuPath)]
        public static void BindSurfaceImpactAudioClips()
        {
            CoopAudioCatalogAsset catalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(AudioCatalogAssetPath);
            if (catalog == null)
            {
                Debug.LogError($"[F3-S05] CoopAudioCatalogAsset not found at '{AudioCatalogAssetPath}'.");
                return;
            }

            catalog.ImpactConcreteClips = LoadImpactClipSet("impactMining_00");
            catalog.ImpactMetalClips = LoadImpactClipSet("impactMetal_light_00");
            catalog.ImpactWoodClips = LoadImpactClipSet("impactWood_light_00");
            catalog.ImpactDirtClips = LoadImpactClipSet("impactSoft_medium_00");
            catalog.ImpactGenericClips = LoadImpactClipSet("impactGeneric_light_00");

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log(
                $"[F3-S05] Bound surface impact clips to CoopAudioCatalog: " +
                $"Concrete={catalog.ImpactConcreteClips.Length}, Metal={catalog.ImpactMetalClips.Length}, " +
                $"Wood={catalog.ImpactWoodClips.Length}, Dirt={catalog.ImpactDirtClips.Length}, Generic={catalog.ImpactGenericClips.Length}.");
        }

        [MenuItem(WireAshCreekMenuPath)]
        public static void WireAshCreekBallisticsAndTargets()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid() || !string.Equals(active.path, ArenaScenePath, StringComparison.OrdinalIgnoreCase))
                active = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);

            CoopZombieMatchController matchCtrl = UnityEngine.Object.FindAnyObjectByType<CoopZombieMatchController>();
            if (matchCtrl == null)
            {
                Debug.LogError($"[S058] CoopZombieMatchController not found in '{ArenaScenePath}'.");
                return;
            }

            if (matchCtrl.GetComponent<CoopBallisticsRuntimeBootstrap>() == null)
            {
                matchCtrl.gameObject.AddComponent<CoopBallisticsRuntimeBootstrap>();
                EditorUtility.SetDirty(matchCtrl.gameObject);
            }

            Material bunkerConcreteMat = AssetDatabase.LoadAssetAtPath<Material>(BunkerConcreteMatPath);
            Material woodMat = AssetDatabase.LoadAssetAtPath<Material>(PlankWoodMatPath);
            Material metalMat = AssetDatabase.LoadAssetAtPath<Material>(MetalMatPath);
            Material glassMat = GetOrCreateFracturableGlassMaterial();

            // Fix Z0 Spawn Courtyard cover blocks from glaring metal to matte dark concrete.
            FixCoverBlockMaterial("Cover_Z0_GuardCrateA", bunkerConcreteMat);
            FixCoverBlockMaterial("Cover_Z0_GuardCrateB", bunkerConcreteMat);

            RemoveTargetsInActiveScene();

            var targetsRoot = new GameObject(TargetsRootName);
            NavMeshModifier navMod = targetsRoot.AddComponent<NavMeshModifier>();
            navMod.overrideArea = false;
            navMod.ignoreFromBuild = true;

            // Player spawns at (-36, 0.05, 0) facing +X inside Z0_StartOutpost (far outside Z3 14m ring and >= 20m from windows).
            // 1. Fracturable Concrete Cover Block directly ahead of spawn
            var concreteCoverGo = new GameObject("Fracturable_ConcreteCover");
            concreteCoverGo.transform.SetParent(targetsRoot.transform, false);
            concreteCoverGo.transform.localPosition = new Vector3(-29.5f, 0f, 0f);
            concreteCoverGo.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            var concreteProp = concreteCoverGo.AddComponent<CoopFracturableProp>();
            concreteProp.Configure(
                FracturableMaterialPreset.Concrete,
                new Vector3Int(4, 2, 2),
                new Vector3(2.4f, 1.2f, 0.7f),
                bunkerConcreteMat,
                bunkerConcreteMat);

            // 2. Two Breakable Wooden Crates (to the right of player view along -Z)
            CreateFracturableCrate(targetsRoot.transform, "Fracturable_WoodCrate_A", new Vector3(-29.5f, 0f, -3.2f), woodMat);
            CreateFracturableCrate(targetsRoot.transform, "Fracturable_WoodCrate_B", new Vector3(-29.5f, 0f, -4.8f), woodMat);

            // 3. Angled Steel Ricochet Plate + 2 Sleeping Physics Barrels (to the left along +Z)
            GameObject steelPlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            steelPlate.name = "Ricochet_AngledSteelPlate";
            steelPlate.transform.SetParent(targetsRoot.transform, false);
            steelPlate.transform.localPosition = new Vector3(-25.5f, 0.85f, 3.6f);
            steelPlate.transform.localRotation = Quaternion.Euler(0f, 9.5f, 0f);
            steelPlate.transform.localScale = new Vector3(2.2f, 1.6f, 0.08f);
            steelPlate.GetComponent<MeshRenderer>().sharedMaterial = metalMat;
            steelPlate.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            steelPlate.AddComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Metal;

            CreatePhysicsBarrel(targetsRoot.transform, "PhysicsProp_SteelBarrel_A", new Vector3(-27.2f, 0.55f, 2.2f), metalMat);
            CreatePhysicsBarrel(targetsRoot.transform, "PhysicsProp_SteelBarrel_B", new Vector3(-27.2f, 0.55f, 4.6f), metalMat);

            // 4. Shatterable Security Glass Frame + Glass Pane
            var glassFrameGo = new GameObject("Fracturable_GlassFrame");
            glassFrameGo.transform.SetParent(targetsRoot.transform, false);
            glassFrameGo.transform.localPosition = new Vector3(-27.5f, 0f, -1.6f);
            glassFrameGo.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);

            var glassPaneGo = new GameObject("Fracturable_GlassPane");
            glassPaneGo.transform.SetParent(glassFrameGo.transform, false);
            glassPaneGo.transform.localPosition = new Vector3(0f, 0.10f, 0f);
            var glassProp = glassPaneGo.AddComponent<CoopFracturableProp>();
            glassProp.Configure(
                FracturableMaterialPreset.Glass,
                new Vector3Int(4, 3, 1),
                new Vector3(2.0f, 1.5f, 0.06f),
                glassMat,
                glassMat,
                collapseThresholdRatio: 0.70f);

            CreateFrameBar(glassFrameGo.transform, "Frame_Bottom", new Vector3(0f, 0.05f, 0f), new Vector3(2.14f, 0.10f, 0.12f), metalMat);
            CreateFrameBar(glassFrameGo.transform, "Frame_Top", new Vector3(0f, 1.65f, 0f), new Vector3(2.14f, 0.10f, 0.12f), metalMat);
            CreateFrameBar(glassFrameGo.transform, "Frame_Left", new Vector3(-1.05f, 0.85f, 0f), new Vector3(0.10f, 1.50f, 0.12f), metalMat);
            CreateFrameBar(glassFrameGo.transform, "Frame_Right", new Vector3(1.05f, 0.85f, 0f), new Vector3(0.10f, 1.50f, 0.12f), metalMat);

            EditorUtility.SetDirty(targetsRoot);
            EditorSceneManager.MarkSceneDirty(active);
            EditorSceneManager.SaveScene(active, ArenaScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log("[S058] Wired CoopBallisticsRuntimeBootstrap, matte concrete cover, and Courtyard physics targets in CZ_Arena_AshCreek.");
        }

        [MenuItem(RemoveTargetsMenuPath)]
        public static void RemoveAshCreekBallisticsTargets()
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid() || !string.Equals(active.path, ArenaScenePath, StringComparison.OrdinalIgnoreCase))
                active = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);

            if (RemoveTargetsInActiveScene())
            {
                EditorSceneManager.MarkSceneDirty(active);
                EditorSceneManager.SaveScene(active, ArenaScenePath);
                AssetDatabase.SaveAssets();
            }
        }

        private static bool RemoveTargetsInActiveScene()
        {
            bool removed = false;
            GameObject existing = GameObject.Find(TargetsRootName);
            while (existing != null)
            {
                UnityEngine.Object.DestroyImmediate(existing);
                removed = true;
                existing = GameObject.Find(TargetsRootName);
            }
            return removed;
        }

        private static void FixCoverBlockMaterial(string objectName, Material matteConcreteMat)
        {
            if (matteConcreteMat == null)
                return;

            GameObject go = GameObject.Find(objectName);
            if (go == null)
                return;

            CoopAudioSurfaceTag[] audioTags = go.GetComponentsInChildren<CoopAudioSurfaceTag>(true);
            for (int i = 0; i < audioTags.Length; i++)
            {
                audioTags[i].Surface = CoopSurfaceAudioTag.Concrete;
                EditorUtility.SetDirty(audioTags[i]);
            }

            MeshRenderer[] renderers = go.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].sharedMaterial = matteConcreteMat;
                if (renderers[i].GetComponent<CoopBallisticSurfaceTag>() == null)
                    renderers[i].gameObject.AddComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Concrete;
                else
                    renderers[i].GetComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Concrete;
                EditorUtility.SetDirty(renderers[i]);
            }
        }

        private static void CreateFracturableCrate(Transform parent, string name, Vector3 localPos, Material woodMat)
        {
            var crateGo = new GameObject(name);
            crateGo.transform.SetParent(parent, false);
            crateGo.transform.localPosition = localPos;
            var prop = crateGo.AddComponent<CoopFracturableProp>();
            prop.Configure(
                FracturableMaterialPreset.Wood,
                new Vector3Int(3, 2, 2),
                new Vector3(1.2f, 1.0f, 1.0f),
                woodMat,
                woodMat);
        }

        private static void CreatePhysicsBarrel(Transform parent, string name, Vector3 localPos, Material metalMat)
        {
            GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = name;
            barrel.transform.SetParent(parent, false);
            barrel.transform.localPosition = localPos;
            barrel.transform.localScale = new Vector3(0.62f, 0.55f, 0.62f);
            barrel.GetComponent<MeshRenderer>().sharedMaterial = metalMat;
            barrel.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            barrel.AddComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Metal;
            var rb = barrel.AddComponent<Rigidbody>();
            rb.mass = 24f;
            rb.linearDamping = 0.25f;
            rb.angularDamping = 0.35f;
            rb.Sleep();
            barrel.AddComponent<CoopBallisticPhysicsProp>();
        }

        private static void CreateFrameBar(Transform parent, string name, Vector3 localPos, Vector3 scale, Material metalMat)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = localPos;
            bar.transform.localScale = scale;
            bar.GetComponent<MeshRenderer>().sharedMaterial = metalMat;
            bar.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            bar.AddComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Metal;
        }

        private static Material GetOrCreateFracturableGlassMaterial()
        {
            Directory.CreateDirectory(OutputDir);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(GlassMatAssetPath);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
            if (litShader == null)
                return mat;

            bool created = mat == null;
            if (created)
                mat = new Material(litShader);
            else
                mat.shader = litShader;

            mat.SetColor("_BaseColor", new Color(0.62f, 0.86f, 0.96f, 0.42f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Smoothness", 0.92f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;

            if (created)
                AssetDatabase.CreateAsset(mat, GlassMatAssetPath);
            else
                EditorUtility.SetDirty(mat);
            return mat;
        }

        private static AudioClip[] LoadImpactClipSet(string filePrefix)
        {
            var clips = new AudioClip[4];
            int count = 0;
            for (int i = 0; i < 4; i++)
            {
                string path = $"{CombatFeedbackAudioDir}/{filePrefix}{i}.ogg";
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null)
                    clips[count++] = clip;
            }

            if (count == 4)
                return clips;

            var trimmed = new AudioClip[count];
            Array.Copy(clips, trimmed, count);
            return trimmed;
        }

        private static void GenerateAtlasTriplet(SurfaceAtlasKind kind, string prefix)
        {
            var heightBuffer = new float[AtlasSize * AtlasSize];
            var albedoPixels = new Color32[AtlasSize * AtlasSize];
            var normalPixels = new Color32[AtlasSize * AtlasSize];
            var maskPixels = new Color32[AtlasSize * AtlasSize];

            // Pre-fill flat background / strict zero border
            for (int i = 0; i < albedoPixels.Length; i++)
            {
                albedoPixels[i] = new Color32(0, 0, 0, 0);
                normalPixels[i] = new Color32(128, 128, 255, 255);
                maskPixels[i] = new Color32(0, 0, 255, 255);
            }

            for (int tileIndex = 0; tileIndex < 4; tileIndex++)
            {
                int tileX = tileIndex & 1;
                int tileY = (tileIndex >> 1) & 1;
                int originX = tileX * TileSize;
                int originY = tileY * TileSize;

                for (int ly = 0; ly < TileSize; ly++)
                {
                    for (int lx = 0; lx < TileSize; lx++)
                    {
                        int gx = originX + lx;
                        int gy = originY + ly;
                        int idx = gy * AtlasSize + gx;

                        if (lx < TileBorderPixels || lx >= TileSize - TileBorderPixels ||
                            ly < TileBorderPixels || ly >= TileSize - TileBorderPixels)
                        {
                            heightBuffer[idx] = 0f;
                            albedoPixels[idx] = new Color32(0, 0, 0, 0);
                            maskPixels[idx] = new Color32(0, 0, 255, 255);
                            continue;
                        }

                        float u = (lx + 0.5f) / TileSize;
                        float v = (ly + 0.5f) / TileSize;
                        PixelSample sample = EvaluateTilePixel(kind, tileIndex, u, v);

                        // Smooth fade near inner border so no hard step appears at the 6-px boundary
                        float edgeDist = Mathf.Min(
                            Mathf.Min(lx - TileBorderPixels, TileSize - 1 - TileBorderPixels - lx),
                            Mathf.Min(ly - TileBorderPixels, TileSize - 1 - TileBorderPixels - ly));
                        float borderFade = Mathf.Clamp01(edgeDist / 6f);
                        sample.Albedo.a *= borderFade;
                        sample.Height *= borderFade;
                        sample.EmissiveMask *= borderFade;
                        sample.CavityAO = Mathf.Lerp(1f, sample.CavityAO, borderFade);

                        heightBuffer[idx] = sample.Height;
                        albedoPixels[idx] = ToColor32(sample.Albedo);
                        maskPixels[idx] = new Color32(
                            ToByte(sample.Smoothness),
                            ToByte(sample.EmissiveMask),
                            ToByte(sample.CavityAO),
                            255);
                    }
                }
            }

            // Compute Sobel tangent-space Normal Map per quadrant (respecting border isolation)
            for (int tileIndex = 0; tileIndex < 4; tileIndex++)
            {
                int tileX = tileIndex & 1;
                int tileY = (tileIndex >> 1) & 1;
                int originX = tileX * TileSize;
                int originY = tileY * TileSize;

                for (int ly = 0; ly < TileSize; ly++)
                {
                    for (int lx = 0; lx < TileSize; lx++)
                    {
                        int gx = originX + lx;
                        int gy = originY + ly;
                        int idx = gy * AtlasSize + gx;

                        if (lx < TileBorderPixels || lx >= TileSize - TileBorderPixels ||
                            ly < TileBorderPixels || ly >= TileSize - TileBorderPixels)
                        {
                            normalPixels[idx] = new Color32(128, 128, 255, 255);
                            continue;
                        }

                        float hTL = SampleTileHeight(heightBuffer, originX, originY, lx - 1, ly + 1);
                        float hT  = SampleTileHeight(heightBuffer, originX, originY, lx,     ly + 1);
                        float hTR = SampleTileHeight(heightBuffer, originX, originY, lx + 1, ly + 1);
                        float hL  = SampleTileHeight(heightBuffer, originX, originY, lx - 1, ly);
                        float hR  = SampleTileHeight(heightBuffer, originX, originY, lx + 1, ly);
                        float hBL = SampleTileHeight(heightBuffer, originX, originY, lx - 1, ly - 1);
                        float hB  = SampleTileHeight(heightBuffer, originX, originY, lx,     ly - 1);
                        float hBR = SampleTileHeight(heightBuffer, originX, originY, lx + 1, ly - 1);

                        float dx = (hTR + 2f * hR + hBR) - (hTL + 2f * hL + hBL);
                        float dy = (hTL + 2f * hT + hTR) - (hBL + 2f * hB + hBR);

                        const float normalStrength = 4.2f;
                        Vector3 n = new Vector3(-dx * normalStrength, -dy * normalStrength, 1f).normalized;
                        normalPixels[idx] = new Color32(
                            ToByte(n.x * 0.5f + 0.5f),
                            ToByte(n.y * 0.5f + 0.5f),
                            ToByte(n.z * 0.5f + 0.5f),
                            255);
                    }
                }
            }

            string albedoPath = $"{OutputDir}/T_LS_BulletImpact_{prefix}_Albedo2x2.png";
            string normalPath = $"{OutputDir}/T_LS_BulletImpact_{prefix}_Normal2x2.png";
            string maskPath   = $"{OutputDir}/T_LS_BulletImpact_{prefix}_Mask2x2.png";

            WritePngTexture(albedoPath, albedoPixels, isLinear: false);
            WritePngTexture(normalPath, normalPixels, isLinear: true);
            WritePngTexture(maskPath,   maskPixels,   isLinear: true);

            ConfigureTextureImporter(albedoPath, isNormalMap: false, isSrgb: true,  alphaIsTransparency: true);
            ConfigureTextureImporter(normalPath, isNormalMap: true,  isSrgb: false, alphaIsTransparency: false);
            ConfigureTextureImporter(maskPath,   isNormalMap: false, isSrgb: false, alphaIsTransparency: false);
        }

        private static PixelSample EvaluateTilePixel(SurfaceAtlasKind kind, int tileIndex, float u, float v)
        {
            switch (kind)
            {
                case SurfaceAtlasKind.Concrete:
                    return EvaluateConcrete(tileIndex, u, v);
                case SurfaceAtlasKind.Metal:
                    return EvaluateMetal(tileIndex, u, v);
                case SurfaceAtlasKind.Wood:
                    return EvaluateWood(tileIndex, u, v);
                case SurfaceAtlasKind.Special:
                    return EvaluateSpecial(tileIndex, u, v);
                case SurfaceAtlasKind.Glass:
                    return EvaluateGlass(tileIndex, u, v);
                default:
                    return default;
            }
        }

        private static PixelSample EvaluateConcrete(int tileIndex, float u, float v)
        {
            float cx = 0.5f + (tileIndex - 1.5f) * 0.015f;
            float cy = 0.5f - (tileIndex % 2 == 0 ? 0.01f : -0.01f);
            float dx = u - cx;
            float dy = v - cy;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float angle = Mathf.Atan2(dy, dx);

            float pitRadius = 0.095f + tileIndex * 0.025f;
            float spallRadius = pitRadius * 1.85f;
            float crackCount = 3f + tileIndex * 2f;

            float jag = 0.022f * Mathf.Sin(angle * (5f + tileIndex) + tileIndex * 1.7f)
                      + 0.014f * Mathf.Cos(angle * (9f + tileIndex * 2f) - 0.8f)
                      + 0.008f * ValueNoise(u * 26f + tileIndex * 11f, v * 26f);

            float rWarped = r + jag;
            float pitMask = 1f - SmoothStep(pitRadius * 0.65f, pitRadius * 1.05f, rWarped);
            float rimMask = SmoothStep(pitRadius * 0.85f, pitRadius * 1.15f, rWarped) *
                            (1f - SmoothStep(spallRadius * 0.90f, spallRadius * 1.35f, rWarped));

            // Radial hairline cracks
            float crackWave = Mathf.Abs(Mathf.Sin(angle * crackCount * 0.5f + ValueNoise(u * 14f, v * 14f) * 0.9f));
            float crackWidth = Mathf.Lerp(0.06f, 0.02f, Mathf.Clamp01(r / 0.42f));
            float crackMask = (1f - SmoothStep(0f, crackWidth, crackWave)) *
                              SmoothStep(pitRadius * 0.7f, pitRadius * 1.1f, r) *
                              (1f - SmoothStep(spallRadius, spallRadius * 1.7f, r));

            float grain = ValueNoise(u * 38f + tileIndex * 7f, v * 38f);
            float height = -1.0f * pitMask + 0.34f * rimMask * (0.7f + 0.3f * grain) - 0.45f * crackMask;

            Color dustColor = new Color(0.78f, 0.77f, 0.74f, 1f) * (0.85f + 0.25f * grain);
            Color pitColor = new Color(0.016f, 0.016f, 0.020f, 1f);
            Color crackColor = new Color(0.04f, 0.04f, 0.05f, 1f);

            float alpha = Mathf.Clamp01(Mathf.Max(pitMask, Mathf.Max(rimMask * 0.94f, crackMask * 0.88f)));
            Color col = Color.Lerp(dustColor, pitColor, pitMask);
            col = Color.Lerp(col, crackColor, crackMask * 0.90f);
            col.a = alpha;

            return new PixelSample
            {
                Height = height,
                Albedo = col,
                Smoothness = Mathf.Lerp(0.25f, 0.05f, Mathf.Clamp01(pitMask + rimMask * 0.5f)),
                EmissiveMask = 0f,
                CavityAO = Mathf.Clamp01(1.0f - pitMask * 0.94f - crackMask * 0.65f)
            };
        }

        private static PixelSample EvaluateMetal(int tileIndex, float u, float v)
        {
            float dx = u - 0.5f;
            float dy = v - 0.5f;
            if (tileIndex == 3)
            {
                // Deflection scuff streak
                dy *= 0.42f;
                dx *= 1.55f;
            }
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float angle = Mathf.Atan2(dy, dx);

            float holeRadius = tileIndex == 0 ? 0.085f : (tileIndex == 1 ? 0.115f : (tileIndex == 2 ? 0.145f : 0.095f));
            float jag = (tileIndex == 2 ? 0.025f : 0.012f) * Mathf.Sin(angle * (6f + tileIndex) + 0.7f);
            float rW = r + jag;

            float coreMask = 1f - SmoothStep(holeRadius * 0.72f, holeRadius, rW);
            float peeledLip = SmoothStep(holeRadius * 0.85f, holeRadius * 1.10f, rW) *
                              (1f - SmoothStep(holeRadius * 1.18f, holeRadius * 1.68f, rW));
            float heatHalo = SmoothStep(holeRadius * 1.15f, holeRadius * 1.55f, rW) *
                             (1f - SmoothStep(holeRadius * 1.60f, holeRadius * 2.45f, rW));

            float microNoise = ValueNoise(u * 32f + tileIndex * 9f, v * 32f);
            float height = -1.0f * coreMask + 0.42f * peeledLip * (0.75f + 0.25f * microNoise);

            Color coreCol = new Color(0.008f, 0.008f, 0.012f, 1f);
            Color bareSteel = new Color(0.88f, 0.90f, 0.94f, 1f) * (0.88f + 0.18f * microNoise);
            Color scorchBlue = new Color(0.12f, 0.10f, 0.09f, 1f);

            Color col = Color.Lerp(scorchBlue, bareSteel, peeledLip / Mathf.Max(0.001f, Mathf.Max(peeledLip, heatHalo)));
            col = Color.Lerp(col, coreCol, coreMask);
            float alpha = Mathf.Clamp01(Mathf.Max(coreMask, Mathf.Max(peeledLip, heatHalo * 0.78f)));
            col.a = alpha;

            float emissive = tileIndex == 0
                ? peeledLip * 0.35f
                : Mathf.Clamp01(peeledLip * 0.85f + coreMask * 0.35f);

            return new PixelSample
            {
                Height = height,
                Albedo = col,
                Smoothness = Mathf.Clamp01(Mathf.Lerp(0.25f, 0.96f, peeledLip)),
                EmissiveMask = emissive,
                CavityAO = Mathf.Clamp01(1.0f - coreMask * 0.96f)
            };
        }

        private static PixelSample EvaluateWood(int tileIndex, float u, float v)
        {
            float dx = u - 0.5f;
            float dy = v - 0.5f;
            bool verticalGrain = (tileIndex & 1) == 0;
            float along = verticalGrain ? dy : dx;
            float across = verticalGrain ? dx : dy;

            float grainNoise = ValueNoise(u * (verticalGrain ? 42f : 10f) + tileIndex * 5f,
                                          v * (verticalGrain ? 10f : 42f) + tileIndex * 3f);

            float ellipticalR = Mathf.Sqrt((across * across) / (0.095f * 0.095f) + (along * along) / (0.21f * 0.21f));
            float splinterR = ellipticalR - 0.28f * grainNoise;

            float coreMask = 1f - SmoothStep(0.55f, 0.82f, splinterR);
            float splinterMask = SmoothStep(0.65f, 0.90f, splinterR) * (1f - SmoothStep(1.15f, 1.85f, splinterR));
            float fiberRidge = Mathf.Abs(Mathf.Sin((verticalGrain ? u : v) * 95f + grainNoise * 3f));
            float tornFibers = splinterMask * (0.45f + 0.55f * fiberRidge);

            float height = -0.95f * coreMask + 0.32f * tornFibers;
            Color holeCol = new Color(0.051f, 0.027f, 0.016f, 1f);
            Color paleSplinter = new Color(0.76f, 0.58f, 0.36f, 1f) * (0.82f + 0.25f * grainNoise);
            Color outerChar = new Color(0.24f, 0.15f, 0.08f, 1f);

            Color col = Color.Lerp(outerChar, paleSplinter, fiberRidge);
            col = Color.Lerp(col, holeCol, coreMask);
            col.a = Mathf.Clamp01(Mathf.Max(coreMask, tornFibers * 0.95f));

            return new PixelSample
            {
                Height = height,
                Albedo = col,
                Smoothness = Mathf.Lerp(0.18f, 0.06f, coreMask),
                EmissiveMask = coreMask * 0.15f,
                CavityAO = Mathf.Clamp01(1.0f - coreMask * 0.92f)
            };
        }

        private static PixelSample EvaluateSpecial(int tileIndex, float u, float v)
        {
            if (tileIndex == 0 || tileIndex == 1)
            {
                // M870 Pump close-range shredded ("saçaklı") blast crater + satellite buckshot pockmarks
                float dx = u - 0.5f;
                float dy = v - 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx);

                float lobeFreq = tileIndex == 0 ? 6f : 7f;
                float tearFingers = 0.065f * Mathf.Pow(Mathf.Abs(Mathf.Sin(angle * lobeFreq * 0.5f + tileIndex * 1.3f)), 0.7f)
                                  + 0.032f * ValueNoise(u * 22f + tileIndex * 19f, v * 22f);

                float tornCore = 1f - SmoothStep(0.16f, 0.28f + tearFingers * 0.72f, r);
                float jaggedRim = SmoothStep(0.18f, 0.26f + tearFingers * 0.75f, r) *
                                  (1f - SmoothStep(0.30f + tearFingers, 0.44f + tearFingers, r));

                // 7 satellite pellet pockmarks around the central crater
                float satMask = 0f;
                for (int s = 0; s < 7; s++)
                {
                    float a = (s / 7f) * Mathf.PI * 2f + tileIndex * 0.55f;
                    float rad = 0.28f + 0.08f * ((s * 37) % 3) * 0.5f;
                    float sx = 0.5f + Mathf.Cos(a) * rad;
                    float sy = 0.5f + Mathf.Sin(a) * rad;
                    float sr = Mathf.Sqrt((u - sx) * (u - sx) + (v - sy) * (v - sy));
                    satMask = Mathf.Max(satMask, 1f - SmoothStep(0.024f, 0.048f, sr));
                }

                float height = -1.0f * Mathf.Max(tornCore, satMask * 0.88f) + 0.36f * jaggedRim;
                Color coreCol = new Color(0.016f, 0.016f, 0.020f, 1f);
                Color rimCol = new Color(0.74f, 0.72f, 0.68f, 1f);
                Color col = Color.Lerp(rimCol, coreCol, Mathf.Max(tornCore, satMask));
                col.a = Mathf.Clamp01(Mathf.Max(tornCore, Mathf.Max(jaggedRim * 0.94f, satMask)));

                return new PixelSample
                {
                    Height = height,
                    Albedo = col,
                    Smoothness = 0.14f,
                    EmissiveMask = tornCore * 0.25f,
                    CavityAO = Mathf.Clamp01(1.0f - Mathf.Max(tornCore, satMask) * 0.94f)
                };
            }

            if (tileIndex == 2)
            {
                // Elongated Ricochet Gouge Trench (v spans 0.14..0.86, narrow u)
                float vNorm = Mathf.Clamp01((v - 0.14f) / 0.72f);
                float inSpan = SmoothStep(0.12f, 0.18f, v) * (1f - SmoothStep(0.82f, 0.88f, v));
                float halfWidth = Mathf.Lerp(0.068f, 0.022f, vNorm);
                float centerDrift = 0.015f * Mathf.Sin(vNorm * 8f);
                float du = Mathf.Abs(u - (0.5f + centerDrift));

                float trenchMask = (1f - SmoothStep(halfWidth * 0.45f, halfWidth, du)) * inSpan;
                float rimMask = SmoothStep(halfWidth * 0.65f, halfWidth * 1.15f, du) *
                                (1f - SmoothStep(halfWidth * 1.35f, halfWidth * 2.25f, du)) * inSpan;

                float height = -0.92f * trenchMask * (1.15f - 0.45f * vNorm) + 0.35f * rimMask;
                Color trenchCol = Color.Lerp(new Color(0.14f, 0.14f, 0.16f, 1f), new Color(0.75f, 0.78f, 0.82f, 1f), vNorm * 0.65f);
                Color rimCol = new Color(0.82f, 0.84f, 0.88f, 1f);
                Color col = Color.Lerp(rimCol, trenchCol, trenchMask);
                col.a = Mathf.Clamp01(Mathf.Max(trenchMask, rimMask * 0.85f));

                return new PixelSample
                {
                    Height = height,
                    Albedo = col,
                    Smoothness = Mathf.Lerp(0.35f, 0.90f, rimMask),
                    EmissiveMask = Mathf.Clamp01(trenchMask * (1f - 0.3f * vNorm) + rimMask * 0.55f),
                    CavityAO = Mathf.Clamp01(1.0f - trenchMask * 0.78f)
                };
            }

            // Tile 3: Arc-Relay Disruptor / Incendiary Charred Scorch Crater
            {
                float dx = u - 0.5f;
                float dy = v - 0.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx);
                float noise = ValueNoise(u * 20f + 13f, v * 20f + 7f);

                float moltenCore = 1f - SmoothStep(0.08f, 0.18f + 0.03f * noise, r);
                float crackPattern = (1f - SmoothStep(0f, 0.09f, Mathf.Abs(Mathf.Sin(angle * 4f + noise * 2.2f)))) *
                                     (1f - SmoothStep(0.16f, 0.34f, r));
                float sootHalo = 1f - SmoothStep(0.20f, 0.43f + 0.04f * noise, r);

                float height = -0.85f * moltenCore - 0.35f * crackPattern + 0.18f * (sootHalo - moltenCore);
                Color sootCol = new Color(0.07f, 0.07f, 0.08f, 1f);
                Color hotTint = new Color(0.45f, 0.45f, 0.48f, 1f);
                Color col = Color.Lerp(sootCol, hotTint, Mathf.Clamp01(moltenCore * 0.65f + crackPattern * 0.45f));
                col.a = Mathf.Clamp01(Mathf.Max(sootHalo * 0.94f, Mathf.Max(moltenCore, crackPattern)));

                return new PixelSample
                {
                    Height = height,
                    Albedo = col,
                    Smoothness = Mathf.Lerp(0.10f, 0.72f, moltenCore),
                    EmissiveMask = Mathf.Clamp01(moltenCore * 0.98f + crackPattern * 0.85f),
                    CavityAO = Mathf.Clamp01(1.0f - moltenCore * 0.65f)
                };
            }
        }

        private static PixelSample EvaluateGlass(int tileIndex, float u, float v)
        {
            float dx = u - 0.5f;
            float dy = v - 0.5f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float angle = Mathf.Atan2(dy, dx);

            float pinhole = 1f - SmoothStep(0.03f, 0.065f, r);
            float radialRays = (1f - SmoothStep(0f, 0.055f, Mathf.Abs(Mathf.Sin(angle * (6f + tileIndex) + 0.4f)))) *
                               (1f - SmoothStep(0.28f, 0.44f, r));
            float rings = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(r * 58f + tileIndex * 1.1f)), 6f) *
                          SmoothStep(0.05f, 0.10f, r) * (1f - SmoothStep(0.24f, 0.40f, r));

            float crackMask = Mathf.Clamp01(Mathf.Max(radialRays, rings));
            float height = -0.75f * pinhole + 0.30f * crackMask;

            Color glassEdge = new Color(0.86f, 0.94f, 0.98f, 1f);
            Color holeCol = new Color(0.14f, 0.18f, 0.22f, 1f);
            Color col = Color.Lerp(glassEdge, holeCol, pinhole);
            col.a = Mathf.Clamp01(Mathf.Max(pinhole, crackMask * 0.90f));

            return new PixelSample
            {
                Height = height,
                Albedo = col,
                Smoothness = 0.95f,
                EmissiveMask = 0f,
                CavityAO = Mathf.Clamp01(1.0f - pinhole * 0.70f)
            };
        }

        private static float SampleTileHeight(float[] heights, int originX, int originY, int lx, int ly)
        {
            int cx = Mathf.Clamp(lx, 0, TileSize - 1);
            int cy = Mathf.Clamp(ly, 0, TileSize - 1);
            return heights[(originY + cy) * AtlasSize + (originX + cx)];
        }

        private static void WritePngTexture(string assetPath, Color32[] pixels, bool isLinear)
        {
            var tex = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, mipChain: false, linear: isLinear);
            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllBytes(assetPath, png);
        }

        private static void ConfigureTextureImporter(
            string assetPath,
            bool isNormalMap,
            bool isSrgb,
            bool alphaIsTransparency)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = isSrgb;
            importer.alphaIsTransparency = alphaIsTransparency;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.maxTextureSize = AtlasSize;
            importer.SaveAndReimport();
        }

        private static void CreateOrUpdateMaterial(
            Shader shader,
            string matName,
            string atlasPrefix,
            Color baseColor,
            float normalStrength,
            float smoothnessMin,
            float smoothnessMax,
            Color heatGlowColor,
            int drawOrder)
        {
            string matPath = $"{OutputDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            bool created = mat == null;
            if (created)
                mat = new Material(shader);
            else
                mat.shader = shader;

            Texture2D albedoTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OutputDir}/T_LS_BulletImpact_{atlasPrefix}_Albedo2x2.png");
            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OutputDir}/T_LS_BulletImpact_{atlasPrefix}_Normal2x2.png");
            Texture2D maskTex   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{OutputDir}/T_LS_BulletImpact_{atlasPrefix}_Mask2x2.png");

            mat.SetTexture(CoopBulletImpactAssetLibrary.BaseMapId, albedoTex);
            mat.SetTexture(CoopBulletImpactAssetLibrary.NormalMapId, normalTex);
            mat.SetTexture(CoopBulletImpactAssetLibrary.MaskMapId, maskTex);
            mat.SetColor(CoopBulletImpactAssetLibrary.BaseColorId, baseColor);
            mat.SetFloat(CoopBulletImpactAssetLibrary.NormalStrengthId, normalStrength);
            mat.SetFloat(CoopBulletImpactAssetLibrary.SmoothnessMinId, smoothnessMin);
            mat.SetFloat(CoopBulletImpactAssetLibrary.SmoothnessMaxId, smoothnessMax);
            mat.SetColor(CoopBulletImpactAssetLibrary.HeatGlowColorId, heatGlowColor);
            mat.SetFloat(CoopBulletImpactAssetLibrary.HeatGlowIntensityId, 0f);
            mat.SetFloat(CoopBulletImpactAssetLibrary.AlphaCutoffId, 0.03f);
            mat.SetFloat(CoopBulletImpactAssetLibrary.OpacityId, 0.98f);
            mat.SetFloat(CoopBulletImpactAssetLibrary.DrawOrderId, drawOrder);

            if (created)
                AssetDatabase.CreateAsset(mat, matPath);
            else
                EditorUtility.SetDirty(mat);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            if (Mathf.Abs(edge1 - edge0) < 1e-6f)
                return x >= edge1 ? 1f : 0f;
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float ValueNoise(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float u = fx * fx * (3f - 2f * fx);
            float v = fy * fy * (3f - 2f * fy);

            float a = Hash01(ix, iy);
            float b = Hash01(ix + 1, iy);
            float c = Hash01(ix, iy + 1);
            float d = Hash01(ix + 1, iy + 1);
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        private static float Hash01(int x, int y)
        {
            uint h = unchecked((uint)(x * 374761393 + y * 668265263));
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777215f;
        }

        private static byte ToByte(float v)
        {
            return (byte)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f);
        }

        private static Color32 ToColor32(Color c)
        {
            return new Color32(ToByte(c.r), ToByte(c.g), ToByte(c.b), ToByte(c.a));
        }
    }
}
