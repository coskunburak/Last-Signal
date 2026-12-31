using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using LastSignal.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S033 Editor Authoring Menu:
    /// Generates/updates the 4 URP 17.5.0 VolumeProfile assets (PowerOff, PowerOn, Blackout, Exfil)
    /// under Assets/LastSignal/Settings/Rendering/LightingProfiles/ and wires CoopLightingController
    /// + ViaScripting camera mode in CZ_Arena_AshCreek.unity.
    /// </summary>
    public static class CoopS033LightingAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/16. Build S033 Night & Blackout Lighting Profiles & Validate";
        public const string ProfilesDir = "Assets/LastSignal/Settings/Rendering/LightingProfiles";
        public const string DefaultVolumeProfilePath = "Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset";
        public const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";

        public const string PowerOffProfilePath = ProfilesDir + "/VP_S033_PowerOff.asset";
        public const string PowerOnProfilePath = ProfilesDir + "/VP_S033_PowerOn.asset";
        public const string BlackoutProfilePath = ProfilesDir + "/VP_S033_Blackout.asset";
        public const string ExfilProfilePath = ProfilesDir + "/VP_S033_Exfil.asset";
        public const string ProductionVolumeProfilePath = ProfilesDir + "/V_AshCreek_Production.asset";
        public const string MaterialsDir = "Assets/LastSignal/Materials";
        public const string TexturesDir = "Assets/LastSignal/Textures";
        public const string SconceBulbMatPath = MaterialsDir + "/M_EmergencySconceBulb_URPLit.mat";
        public const string SconceHousingMatPath = MaterialsDir + "/M_EmergencySconceHousing_URPLit.mat";
        public const string ExitSignMatPath = MaterialsDir + "/M_EmergencyExitSign_HDR_Red.mat";
        public const string ExitSignHousingMatPath = MaterialsDir + "/M_EmergencyExitHousing_URPLit.mat";
        public const string ExitSignTexPath = TexturesDir + "/T_EmergencyExitSign.png";
        public const string FlashlightConeMatPath = MaterialsDir + "/M_FlashlightVolumetricCone.mat";
        public const string FlashlightBeamMatPath = MaterialsDir + "/M_FlashlightVolumetricBeam.mat";
        public const string InteriorTubeCoolMatPath = MaterialsDir + "/M_InteriorTubeCool_URPLit.mat";
        public const string InteriorTubeWarmMatPath = MaterialsDir + "/M_InteriorTubeWarm_URPLit.mat";
        public const string FlashlightConeShaderName = "LastSignal/FlashlightCone";

        private static readonly Color EmergencyAmberColor = new Color(1.0f, 0.702f, 0.361f, 1f); // #FFB35C
        private static readonly Color EmergencyExitRedColor = new Color(1.0f, 0.133f, 0.133f, 1f); // #FF2222
        private static readonly Color InteriorTubeCoolColor = new Color(0.839f, 0.910f, 1.000f, 1f); // #D6E8FF
        private static readonly Color InteriorTubeWarmColor = new Color(1.000f, 0.878f, 0.698f, 1f); // #FFE0B2

        private static readonly (string Name, Vector3 Pos, float YawDeg, bool IsWarm, float SpotIntensity, float SpotAngle, float SpotRange, float BounceIntensity, float BounceRange)[] InteriorBunkerLightSpecs =
        {
            // Z0_StartOutpost (Spawn Zone — leaves West/SW pocket X:[-56..-46], Z:[-16..-4] dark for flashlight testing)
            ("BayLight_Z0_SpawnCenter",       new Vector3(-34.0f, 4.30f,   0.5f),  0f, false,  95f, 136f, 20f, 56f, 22.0f),
            ("BayLight_Z0_NorthDoorAndPerk",  new Vector3(-32.0f, 4.30f,  10.5f),  0f,  true,  85f, 132f, 19f, 48f, 20.0f),
            ("BayLight_Z0_EastWallBuy",       new Vector3(-24.0f, 4.30f,  -4.5f), 90f,  true,  85f, 132f, 19f, 48f, 20.0f),

            // Z1_NorthDepot (leaves NW pocket X:[-56..-44], Z:[+44..+56] dark)
            ("BayLight_Z1_CenterRelay",       new Vector3(-35.0f, 4.30f,  34.0f),  0f, false,  95f, 136f, 20f, 54f, 22.0f),
            ("BayLight_Z1_EastDoor",          new Vector3(-25.0f, 4.30f,  23.0f), 90f,  true,  85f, 132f, 19f, 46f, 20.0f),

            // Z2_SouthGas (leaves SW pocket X:[-56..-44], Z:[-56..-44] dark)
            ("BayLight_Z2_CenterPump",        new Vector3(-35.0f, 4.30f, -34.0f),  0f,  true,  95f, 136f, 20f, 54f, 22.0f),
            ("BayLight_Z2_EastDoor",          new Vector3(-25.0f, 4.30f, -23.0f), 90f, false,  85f, 132f, 19f, 46f, 20.0f),

            // Z3_PowerCourtyard (leaves SW Showcase Corner & NW Courtyard dark)
            ("BayLight_Z3_GeneratorHub",      new Vector3( 18.0f, 3.66f,   0.5f),  0f, false, 105f, 138f, 22f, 60f, 25.0f),
            ("BayLight_Z3_Workbench",         new Vector3(  4.5f, 3.66f,   3.0f),  0f,  true,  85f, 132f, 19f, 48f, 20.0f),
            ("BayLight_Z3_EastPerk",          new Vector3( 38.0f, 4.30f,   0.0f), 90f,  true,  90f, 134f, 20f, 50f, 22.0f),

            // Z4_NorthRelayExfil (leaves West Exfil Wing X:[-20..-4], Z:[+26..+56] dark)
            ("BayLight_Z4_ExfilPad",          new Vector3( 18.0f, 4.30f,  40.0f),  0f, false,  95f, 136f, 22f, 56f, 24.0f),
            ("BayLight_Z4_EastLane",          new Vector3( 38.0f, 4.30f,  38.0f), 90f,  true,  85f, 132f, 19f, 48f, 21.0f),

            // Z5_SublevelBunker (under BunkerCeiling_Z5 Y=3.72m; leaves West Bunker Wing X:[-20..0], Z:[-56..-24] dark)
            ("BayLight_Z5_SupplyBoxCenter",   new Vector3( 18.0f, 3.72f, -40.0f),  0f,  true,  95f, 136f, 20f, 54f, 22.0f),
            ("BayLight_Z5_EastRelay",         new Vector3( 36.0f, 3.72f, -38.0f), 90f, false,  85f, 132f, 19f, 46f, 20.0f),
        };

        private static readonly (string Name, Vector3 Pos, Vector3 Forward)[] EmergencyExitSpecs =
        {
            ("EmergencyExit_NorthDoor", new Vector3(-2.45f, 2.95f, 10.95f), new Vector3(0f, 0f, -1f)),
            ("EmergencyExit_EastArmory", new Vector3(16.95f, 2.95f, 5.20f), new Vector3(-1f, 0f, 0f)),
            ("EmergencyExit_SouthBay", new Vector3(0.0f, 2.95f, -14.85f), new Vector3(0f, 0f, 1f)),
        };

        private static readonly (string Name, Vector3 Pos, Vector3 Forward)[] EmergencySconceSpecs =
        {
            ("EmergencySconce_NorthDoor_Left",  new Vector3(-4.6f, 2.35f, 10.95f),  new Vector3(0f, 0f, -1f)),
            ("EmergencySconce_NorthDoor_Right", new Vector3( 4.6f, 2.35f, 10.95f),  new Vector3(0f, 0f, -1f)),
            ("EmergencySconce_Courtyard_West",  new Vector3(-16.95f, 2.35f, -1.0f), new Vector3(1f, 0f, 0f)),
            ("EmergencySconce_Courtyard_East",  new Vector3( 16.95f, 2.35f, -2.5f), new Vector3(-1f, 0f, 0f)),
            ("EmergencySconce_Courtyard_South", new Vector3( 0.0f, 2.35f, -14.95f), new Vector3(0f, 0f, 1f)),
            ("EmergencySconce_EastDoor",        new Vector3( 16.95f, 2.35f,  8.5f), new Vector3(-1f, 0f, 0f)),
            ("EmergencySconce_NorthYard_South", new Vector3(-5.0f, 2.35f, 12.05f),  new Vector3(0f, 0f, 1f)),
            ("EmergencySconce_NorthYard_Top",   new Vector3( 0.0f, 2.35f, 31.95f),  new Vector3(0f, 0f, -1f)),
            ("EmergencySconce_Armory_North",    new Vector3( 27.0f, 2.35f, 12.95f), new Vector3(0f, 0f, -1f)),
        };

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS033Lighting()
        {
            SanitizeDefaultVolumeProfile();
            VolumeProfile[] profiles = GenerateOrUpdateVolumeProfiles();

            Scene scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[CoopZombies][S033] Failed to open scene at {ArenaScenePath}.");
                return;
            }

            WireCurrentSceneLighting(profiles);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[CoopZombies][S033] Generated/updated 4 URP VolumeProfile assets and wired CoopLightingController in CZ_Arena_AshCreek.unity.");
        }

        public static void SanitizeDefaultVolumeProfile()
        {
            bool needsRebuild = !File.Exists(DefaultVolumeProfilePath);
            VolumeProfile existing = null;

            if (!needsRebuild)
            {
                string rawText = File.ReadAllText(DefaultVolumeProfilePath);
                if (rawText.Contains("m_Script: {fileID: 0}")
                    || rawText.Contains("CopyPasteTestComponent")
                    || rawText.Contains("TestAnimationCurveVolumeComponent")
                    || rawText.Contains("VolumeComponentSupportedEverywhere")
                    || rawText.Contains("OasisFogVolumeComponent")
                    || rawText.Contains("OutlineVolumeComponent"))
                {
                    needsRebuild = true;
                }
                else
                {
                    existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(DefaultVolumeProfilePath);
                    if (existing == null || existing.components == null)
                    {
                        needsRebuild = true;
                    }
                    else
                    {
                        Object[] allAssets = AssetDatabase.LoadAllAssetsAtPath(DefaultVolumeProfilePath);
                        for (int i = 0; i < allAssets.Length; i++)
                        {
                            if (allAssets[i] == null || IsCorruptedOrTestVolumeComponent(allAssets[i]))
                            {
                                needsRebuild = true;
                                break;
                            }
                        }

                        if (!needsRebuild)
                        {
                            for (int i = 0; i < existing.components.Count; i++)
                            {
                                if (existing.components[i] == null || IsCorruptedOrTestVolumeComponent(existing.components[i]))
                                {
                                    needsRebuild = true;
                                    break;
                                }
                            }
                        }
                    }
                }
            }

            if (needsRebuild)
            {
                const string tempAssetPath = "Assets/LastSignal/Settings/Rendering/_TempCleanDefaultVolumeProfile.asset";
                if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(tempAssetPath) != null)
                    AssetDatabase.DeleteAsset(tempAssetPath);

                VolumeProfile cleanProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                cleanProfile.name = "DefaultVolumeProfile";
                AssetDatabase.CreateAsset(cleanProfile, tempAssetPath);
                PopulateNeutralFallbackComponents(cleanProfile);
                AssetDatabase.SaveAssets();

                File.Copy(tempAssetPath, DefaultVolumeProfilePath, overwrite: true);
                AssetDatabase.DeleteAsset(tempAssetPath);
                AssetDatabase.ImportAsset(DefaultVolumeProfilePath, ImportAssetOptions.ForceUpdate);
                VolumeProfile reloaded = AssetDatabase.LoadAssetAtPath<VolumeProfile>(DefaultVolumeProfilePath);
                if (reloaded != null && reloaded.name != "DefaultVolumeProfile")
                {
                    reloaded.name = "DefaultVolumeProfile";
                    EditorUtility.SetDirty(reloaded);
                    AssetDatabase.SaveAssets();
                }
                return;
            }

            PopulateNeutralFallbackComponents(existing);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssets();
        }

        private static void PopulateNeutralFallbackComponents(VolumeProfile profile)
        {
            if (profile == null)
                return;

            Tonemapping tonemapping = GetOrAddComponent<Tonemapping>(profile);
            tonemapping.active = true;
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;
            EditorUtility.SetDirty(tonemapping);

            ColorAdjustments colorAdjustments = GetOrAddComponent<ColorAdjustments>(profile);
            colorAdjustments.active = true;
            colorAdjustments.postExposure.overrideState = true;
            colorAdjustments.postExposure.value = 0f;
            colorAdjustments.contrast.overrideState = true;
            colorAdjustments.contrast.value = 0f;
            colorAdjustments.saturation.overrideState = true;
            colorAdjustments.saturation.value = 0f;
            colorAdjustments.colorFilter.overrideState = true;
            colorAdjustments.colorFilter.value = Color.white;
            EditorUtility.SetDirty(colorAdjustments);

            Bloom bloom = GetOrAddComponent<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 1.10f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0f;
            EditorUtility.SetDirty(bloom);

            Vignette vignette = GetOrAddComponent<Vignette>(profile);
            vignette.active = true;
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0f;
            EditorUtility.SetDirty(vignette);

            EditorUtility.SetDirty(profile);
        }

        private static bool IsCorruptedOrTestVolumeComponent(Object obj)
        {
            if (obj == null)
                return true;

            System.Type type = obj.GetType();
            string ns = type.Namespace ?? string.Empty;
            string typeName = type.Name ?? string.Empty;
            string objName = obj.name ?? string.Empty;

            if (ns.Contains("Tests"))
                return true;

            return typeName.StartsWith("CopyPasteTestComponent", System.StringComparison.Ordinal)
                || objName.StartsWith("CopyPasteTestComponent", System.StringComparison.Ordinal)
                || typeName == "TestAnimationCurveVolumeComponent"
                || typeName == "VolumeComponentSupportedEverywhere"
                || typeName == "OasisFogVolumeComponent"
                || typeName == "OutlineVolumeComponent";
        }

        public static VolumeProfile[] GenerateOrUpdateVolumeProfiles()
        {
            EnsureDirectory(ProfilesDir);
            SanitizeDefaultVolumeProfile();

            VolumeProfile[] profiles = new VolumeProfile[4];
            profiles[(int)ArenaLightingState.PowerOff] = CreateOrUpdateProfile(PowerOffProfilePath, ArenaLightingState.PowerOff);
            profiles[(int)ArenaLightingState.PowerOn] = CreateOrUpdateProfile(PowerOnProfilePath, ArenaLightingState.PowerOn);
            profiles[(int)ArenaLightingState.Blackout] = CreateOrUpdateProfile(BlackoutProfilePath, ArenaLightingState.Blackout);
            profiles[(int)ArenaLightingState.Exfil] = CreateOrUpdateProfile(ExfilProfilePath, ArenaLightingState.Exfil);
            CreateOrUpdateProfile(ProductionVolumeProfilePath, ArenaLightingState.PowerOff);

            AssetDatabase.SaveAssets();
            return profiles;
        }

        public static CoopLightingController WireCurrentSceneLighting(VolumeProfile[] profiles)
        {
            if (profiles == null || profiles.Length < 4)
                profiles = GenerateOrUpdateVolumeProfiles();

            CoopLightingController controller = Object.FindAnyObjectByType<CoopLightingController>();
            if (controller == null)
            {
                var go = new GameObject("CoopLightingController");
                controller = go.AddComponent<CoopLightingController>();
            }

            Volume[] stateVolumes = new Volume[4];
            for (int i = 0; i < 4; i++)
            {
                ArenaLightingState state = (ArenaLightingState)i;
                string childName = $"Volume_{state}";
                Transform existingChild = controller.transform.Find(childName);
                GameObject volGo = existingChild != null ? existingChild.gameObject : new GameObject(childName);
                volGo.transform.SetParent(controller.transform, false);

                Volume vol = volGo.GetComponent<Volume>();
                if (vol == null)
                    vol = volGo.AddComponent<Volume>();

                vol.isGlobal = true;
                vol.priority = 10f + i * 0.1f;
                vol.sharedProfile = profiles[i];
                vol.weight = state == ArenaLightingState.PowerOff ? 1f : 0f;
                stateVolumes[i] = vol;
            }

            Light directional = FindDirectionalLight();
            Camera mainCam = Camera.main ?? Object.FindAnyObjectByType<Camera>();
            if (mainCam != null)
                RenderPipelineAdapter.ConfigureCameraVolumeViaScripting(mainCam, mainCam.transform);

            Light[] sceneFloodlights = FindFacilityFloodlights();
            (Light[] sconceLights, Renderer[] sconceRenderers) = BuildOrUpdateEmergencySconces();
            BuildOrUpdateEmergencyExitSigns();
            BuildOrUpdateInteriorBunkerLights();
            Material beamMat = BuildOrUpdateFlashlightConeMaterial();
            ConfigureScenePlayerViewModelAndFlashlight(mainCam, beamMat);
            ApplyScenePowerOffRenderSettings(directional);

            CoopVolumetricAtmosphereDirector atmosphereDirector = Object.FindAnyObjectByType<CoopVolumetricAtmosphereDirector>();
            controller.ConfigureRig(
                mainCam,
                directional,
                floodlights: sceneFloodlights,
                floodlightFixtures: null,
                exfilBeaconLights: null,
                exfilBeaconRenderers: null,
                stateVolumes: stateVolumes,
                volumetricAtmosphereDirector: atmosphereDirector);
            controller.ConfigureEmergencySconces(sconceLights, sconceRenderers);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static Light[] FindFacilityFloodlights()
        {
            Light[] allLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            var list = new System.Collections.Generic.List<Light>(8);
            for (int i = 0; i < allLights.Length; i++)
            {
                Light l = allLights[i];
                if (l != null && l.name.StartsWith("FacilityFloodlight_", System.StringComparison.Ordinal))
                    list.Add(l);
            }
            return list.ToArray();
        }

        private static (Light[] Lights, Renderer[] Renderers) BuildOrUpdateEmergencySconces()
        {
            EnsureDirectory(MaterialsDir);
            Shader urpLit = RenderPipelineAdapter.FindStandardLitShader() ?? Shader.Find("Universal Render Pipeline/Lit");

            Material bulbMat = AssetDatabase.LoadAssetAtPath<Material>(SconceBulbMatPath);
            if (bulbMat == null)
            {
                bulbMat = new Material(urpLit) { name = "M_EmergencySconceBulb_URPLit" };
                AssetDatabase.CreateAsset(bulbMat, SconceBulbMatPath);
            }
            else if (bulbMat.shader != urpLit)
            {
                bulbMat.shader = urpLit;
            }
            bulbMat.SetColor("_BaseColor", EmergencyAmberColor);
            bulbMat.SetColor("_EmissionColor", EmergencyAmberColor.linear * 2.6f);
            bulbMat.EnableKeyword("_EMISSION");
            bulbMat.SetFloat("_Smoothness", 0.2f);
            EditorUtility.SetDirty(bulbMat);

            Material housingMat = AssetDatabase.LoadAssetAtPath<Material>(SconceHousingMatPath);
            if (housingMat == null)
            {
                housingMat = new Material(urpLit) { name = "M_EmergencySconceHousing_URPLit" };
                AssetDatabase.CreateAsset(housingMat, SconceHousingMatPath);
            }
            else if (housingMat.shader != urpLit)
            {
                housingMat.shader = urpLit;
            }
            housingMat.SetColor("_BaseColor", new Color(0.14f, 0.16f, 0.18f, 1f));
            housingMat.SetFloat("_Metallic", 0.35f);
            housingMat.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(housingMat);

            GameObject root = GameObject.Find("Environment_EmergencySconces");
            if (root != null)
                Object.DestroyImmediate(root);
            root = new GameObject("Environment_EmergencySconces");

            var lights = new Light[EmergencySconceSpecs.Length];
            var renderers = new Renderer[EmergencySconceSpecs.Length];

            for (int i = 0; i < EmergencySconceSpecs.Length; i++)
            {
                var spec = EmergencySconceSpecs[i];
                var sconceGo = new GameObject(spec.Name);
                sconceGo.transform.SetParent(root.transform, false);
                sconceGo.transform.position = spec.Pos;
                sconceGo.transform.rotation = Quaternion.LookRotation(spec.Forward, Vector3.up);

                // Dark bulkhead housing backplate
                GameObject housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
                housing.name = "Housing";
                housing.transform.SetParent(sconceGo.transform, false);
                housing.transform.localScale = new Vector3(0.24f, 0.16f, 0.08f);
                Object.DestroyImmediate(housing.GetComponent<Collider>());
                Renderer housingRend = housing.GetComponent<Renderer>();
                housingRend.sharedMaterial = housingMat;
                housingRend.shadowCastingMode = ShadowCastingMode.Off;

                // Glowing warm amber bulb glass
                GameObject bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulb.name = "Bulb";
                bulb.transform.SetParent(sconceGo.transform, false);
                bulb.transform.localPosition = new Vector3(0f, 0f, 0.055f);
                bulb.transform.localScale = new Vector3(0.16f, 0.10f, 0.08f);
                Object.DestroyImmediate(bulb.GetComponent<Collider>());
                Renderer bulbRend = bulb.GetComponent<Renderer>();
                bulbRend.sharedMaterial = bulbMat;
                bulbRend.shadowCastingMode = ShadowCastingMode.Off;
                renderers[i] = bulbRend;

                // Low-range non-shadow-casting warm amber Point Light
                var lightGo = new GameObject("SconcePointLight");
                lightGo.transform.SetParent(sconceGo.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 0f, 0.26f);
                Light pt = lightGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = EmergencyAmberColor;
                pt.range = 7.2f;
                pt.intensity = 2.6f;
                pt.shadows = LightShadows.None;
                pt.cullingMask = ResolveEnvironmentLightCullingMask();
                lights[i] = pt;
            }

            return (lights, renderers);
        }

        private static void BuildOrUpdateEmergencyExitSigns()
        {
            EnsureDirectory(MaterialsDir);
            EnsureDirectory(TexturesDir);
            Shader urpLit = RenderPipelineAdapter.FindStandardLitShader() ?? Shader.Find("Universal Render Pipeline/Lit");

            Texture2D exitTex = CreateOrUpdateExitSignTexture();

            Material exitMat = AssetDatabase.LoadAssetAtPath<Material>(ExitSignMatPath);
            if (exitMat == null)
            {
                exitMat = new Material(urpLit) { name = "M_EmergencyExitSign_HDR_Red" };
                AssetDatabase.CreateAsset(exitMat, ExitSignMatPath);
            }
            else if (exitMat.shader != urpLit)
            {
                exitMat.shader = urpLit;
            }
            if (exitTex != null)
            {
                exitMat.SetTexture("_BaseMap", exitTex);
                exitMat.SetTexture("_EmissionMap", exitTex);
            }
            exitMat.SetColor("_BaseColor", Color.white);
            exitMat.SetColor("_EmissionColor", Color.white * 3.2f);
            exitMat.EnableKeyword("_EMISSION");
            exitMat.SetFloat("_Smoothness", 0.15f);
            EditorUtility.SetDirty(exitMat);

            Material housingMat = AssetDatabase.LoadAssetAtPath<Material>(ExitSignHousingMatPath);
            if (housingMat == null)
            {
                housingMat = new Material(urpLit) { name = "M_EmergencyExitHousing_URPLit" };
                AssetDatabase.CreateAsset(housingMat, ExitSignHousingMatPath);
            }
            else if (housingMat.shader != urpLit)
            {
                housingMat.shader = urpLit;
            }
            housingMat.SetColor("_BaseColor", new Color(0.08f, 0.09f, 0.10f, 1f));
            housingMat.SetFloat("_Metallic", 0.2f);
            housingMat.SetFloat("_Smoothness", 0.2f);
            EditorUtility.SetDirty(housingMat);

            GameObject root = GameObject.Find("Environment_EmergencyExitSigns");
            if (root != null)
                Object.DestroyImmediate(root);
            root = new GameObject("Environment_EmergencyExitSigns");

            for (int i = 0; i < EmergencyExitSpecs.Length; i++)
            {
                var spec = EmergencyExitSpecs[i];
                var signGo = new GameObject(spec.Name);
                signGo.transform.SetParent(root.transform, false);
                signGo.transform.position = spec.Pos;
                signGo.transform.rotation = Quaternion.LookRotation(spec.Forward, Vector3.up);

                GameObject housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
                housing.name = "Housing";
                housing.transform.SetParent(signGo.transform, false);
                housing.transform.localScale = new Vector3(0.58f, 0.24f, 0.09f);
                Object.DestroyImmediate(housing.GetComponent<Collider>());
                Renderer housingRend = housing.GetComponent<Renderer>();
                housingRend.sharedMaterial = housingMat;
                housingRend.shadowCastingMode = ShadowCastingMode.Off;

                GameObject faceplate = GameObject.CreatePrimitive(PrimitiveType.Quad);
                faceplate.name = "Faceplate";
                faceplate.transform.SetParent(signGo.transform, false);
                faceplate.transform.localPosition = new Vector3(0f, 0f, 0.048f);
                faceplate.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                faceplate.transform.localScale = new Vector3(0.52f, 0.20f, 1f);
                Object.DestroyImmediate(faceplate.GetComponent<Collider>());
                Renderer faceRend = faceplate.GetComponent<Renderer>();
                faceRend.sharedMaterial = exitMat;
                faceRend.shadowCastingMode = ShadowCastingMode.Off;
                faceRend.receiveShadows = false;

                var lightGo = new GameObject("ExitPointLight");
                lightGo.transform.SetParent(signGo.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, -0.04f, 0.22f);
                Light pt = lightGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = EmergencyExitRedColor;
                pt.range = 2.8f;
                pt.intensity = 1.25f;
                pt.shadows = LightShadows.None;
                pt.cullingMask = ResolveEnvironmentLightCullingMask();
            }
        }

        private static void BuildOrUpdateInteriorBunkerLights()
        {
            EnsureDirectory(MaterialsDir);
            Shader urpLit = RenderPipelineAdapter.FindStandardLitShader() ?? Shader.Find("Universal Render Pipeline/Lit");

            Material housingMat = AssetDatabase.LoadAssetAtPath<Material>(SconceHousingMatPath);
            if (housingMat == null)
            {
                housingMat = new Material(urpLit) { name = "M_EmergencySconceHousing_URPLit" };
                AssetDatabase.CreateAsset(housingMat, SconceHousingMatPath);
            }

            Material coolTubeMat = CreateOrUpdateInteriorTubeMaterial(
                InteriorTubeCoolMatPath,
                "M_InteriorTubeCool_URPLit",
                InteriorTubeCoolColor,
                urpLit);
            Material warmTubeMat = CreateOrUpdateInteriorTubeMaterial(
                InteriorTubeWarmMatPath,
                "M_InteriorTubeWarm_URPLit",
                InteriorTubeWarmColor,
                urpLit);

            GameObject root = GameObject.Find("Environment_InteriorBunkerLights");
            if (root != null)
                Object.DestroyImmediate(root);
            root = new GameObject("Environment_InteriorBunkerLights");

            int lightMask = ResolveEnvironmentLightCullingMask();

            for (int i = 0; i < InteriorBunkerLightSpecs.Length; i++)
            {
                var spec = InteriorBunkerLightSpecs[i];
                Color lightColor = spec.IsWarm ? InteriorTubeWarmColor : InteriorTubeCoolColor;
                Material tubeMat = spec.IsWarm ? warmTubeMat : coolTubeMat;

                var fixtureGo = new GameObject(spec.Name);
                fixtureGo.transform.SetParent(root.transform, false);
                fixtureGo.transform.position = spec.Pos;
                fixtureGo.transform.rotation = Quaternion.Euler(0f, spec.YawDeg, 0f);

                GameObject housing = GameObject.CreatePrimitive(PrimitiveType.Cube);
                housing.name = "Housing";
                housing.transform.SetParent(fixtureGo.transform, false);
                housing.transform.localScale = new Vector3(1.24f, 0.08f, 0.22f);
                Object.DestroyImmediate(housing.GetComponent<Collider>());
                Renderer housingRend = housing.GetComponent<Renderer>();
                housingRend.sharedMaterial = housingMat;
                housingRend.shadowCastingMode = ShadowCastingMode.Off;

                GameObject tube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tube.name = "EmissiveTube";
                tube.transform.SetParent(fixtureGo.transform, false);
                tube.transform.localPosition = new Vector3(0f, -0.045f, 0f);
                tube.transform.localScale = new Vector3(1.10f, 0.045f, 0.10f);
                Object.DestroyImmediate(tube.GetComponent<Collider>());
                Renderer tubeRend = tube.GetComponent<Renderer>();
                tubeRend.sharedMaterial = tubeMat;
                tubeRend.shadowCastingMode = ShadowCastingMode.Off;
                tubeRend.receiveShadows = false;

                var spotGo = new GameObject("BayDownSpotLight");
                spotGo.transform.SetParent(fixtureGo.transform, false);
                spotGo.transform.localPosition = new Vector3(0f, -0.08f, 0f);
                spotGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Light spot = spotGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.color = lightColor;
                spot.spotAngle = spec.SpotAngle;
                spot.innerSpotAngle = spec.SpotAngle * 0.48f;
                spot.range = spec.SpotRange;
                spot.intensity = spec.SpotIntensity;
                spot.shadows = LightShadows.None;
                spot.cullingMask = lightMask;

                var bounceGo = new GameObject("BayCeilingBounceLight");
                bounceGo.transform.SetParent(fixtureGo.transform, false);
                bounceGo.transform.localPosition = new Vector3(0f, -0.95f, 0f);
                Light bounce = bounceGo.AddComponent<Light>();
                bounce.type = LightType.Point;
                bounce.color = lightColor;
                bounce.range = spec.BounceRange;
                bounce.intensity = spec.BounceIntensity;
                bounce.shadows = LightShadows.None;
                bounce.cullingMask = lightMask;
            }
        }

        private static Material CreateOrUpdateInteriorTubeMaterial(
            string assetPath,
            string matName,
            Color tint,
            Shader urpLit)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(urpLit) { name = matName };
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetColor("_BaseColor", tint);
            mat.SetColor("_EmissionColor", tint.linear * 3.0f);
            mat.EnableKeyword("_EMISSION");
            mat.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static int ResolveEnvironmentLightCullingMask()
        {
            CoopDualRigLayers.RefreshCache();
            int excluded = 1 << CoopWeaponViewModelRig.ViewModelLayer;
            if (CoopDualRigLayers.FpViewModelMask != 0)
                excluded |= CoopDualRigLayers.FpViewModelMask;
            if (CoopDualRigLayers.LegacyViewModelMask != 0)
                excluded |= CoopDualRigLayers.LegacyViewModelMask;
            return ~excluded;
        }

        private static Texture2D CreateOrUpdateExitSignTexture()
        {
            const int width = 96;
            const int height = 40;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false);
            Color32 bg = new Color32(45, 4, 4, 255);
            Color32 border = new Color32(255, 34, 34, 255);
            Color32 letter = new Color32(255, 80, 65, 255);

            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool isBorder = x < 3 || x >= width - 3 || y < 3 || y >= height - 3;
                    pixels[y * width + x] = isBorder ? border : bg;
                }
            }

            // Crisp 5x7 bitmap glyphs for "E X I T"
            string[] glyphE = { "11111", "10000", "10000", "11110", "10000", "10000", "11111" };
            string[] glyphX = { "10001", "10001", "01010", "00100", "01010", "10001", "10001" };
            string[] glyphI = { "11111", "00100", "00100", "00100", "00100", "00100", "11111" };
            string[] glyphT = { "11111", "00100", "00100", "00100", "00100", "00100", "00100" };
            string[][] word = { glyphE, glyphX, glyphI, glyphT };

            const int scale = 3;
            int totalWordW = (4 * 5 + 3 * 2) * scale;
            int startX = (width - totalWordW) / 2;
            int startY = (height - 7 * scale) / 2;

            for (int c = 0; c < word.Length; c++)
            {
                int charX = startX + c * (5 + 2) * scale;
                for (int row = 0; row < 7; row++)
                {
                    string bits = word[c][6 - row];
                    for (int col = 0; col < 5; col++)
                    {
                        if (bits[col] != '1')
                            continue;
                        for (int sy = 0; sy < scale; sy++)
                        {
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = charX + col * scale + sx;
                                int py = startY + row * scale + sy;
                                if (px >= 0 && px < width && py >= 0 && py < height)
                                    pixels[py * width + px] = letter;
                            }
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();

            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            File.WriteAllBytes(ExitSignTexPath, png);
            AssetDatabase.ImportAsset(ExitSignTexPath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(ExitSignTexPath) is TextureImporter importer)
            {
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(ExitSignTexPath);
        }

        public static Material BuildOrUpdateFlashlightConeMaterial()
        {
            EnsureDirectory(MaterialsDir);
            Shader coneShader = Shader.Find(FlashlightConeShaderName) ?? Shader.Find("Universal Render Pipeline/Unlit");
            if (coneShader == null)
                return null;

            Material beamMat = CreateOrUpdateSingleConeMaterial(FlashlightBeamMatPath, "M_FlashlightVolumetricBeam", coneShader);
            CreateOrUpdateSingleConeMaterial(FlashlightConeMatPath, "M_FlashlightVolumetricCone", coneShader);
            AssetDatabase.SaveAssets();
            return beamMat;
        }

        private static Material CreateOrUpdateSingleConeMaterial(string path, string matName, Shader coneShader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(coneShader) { name = matName };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != coneShader)
            {
                mat.shader = coneShader;
            }

            mat.SetColor("_Color", new Color(1.0f, 0.953f, 0.871f, 1.0f)); // #FFF3DE
            mat.SetFloat("_Intensity", CoopTacticalFlashlightController.DefaultConeBaseIntensity);
            mat.SetFloat("_FirstPersonIntensityScale", 0.14f);
            mat.SetFloat("_FresnelPower", 2.85f);
            mat.SetFloat("_LengthFadePower", 1.85f);
            mat.SetFloat("_OriginStartUv", 0.015f);
            mat.SetFloat("_OriginFadeEndUv", 0.11f);
            mat.SetFloat("_NearFadeDistance", 0.42f);
            mat.SetFloat("_SoftDepthRange", 0.85f);
            mat.SetFloat("_AxialFadeStrength", 0.82f);
            mat.SetFloat("_NoiseScale", 0.85f);
            mat.SetFloat("_NoiseStrength", 0.26f);
            mat.SetFloat("_NoiseScrollSpeed", 0.18f);
            mat.SetFloat("_IsFirstPerson", 0.0f);
            mat.SetFloat("_BeamClampUvMax", 1.0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ConfigureScenePlayerViewModelAndFlashlight(Camera mainCam, Material coneMat)
        {
            CoopPlayerController player = Object.FindAnyObjectByType<CoopPlayerController>();
            if (player == null)
                return;

            CoopTacticalFlashlightController flashlightCtrl = player.GetComponent<CoopTacticalFlashlightController>();
            if (flashlightCtrl == null)
                flashlightCtrl = player.gameObject.AddComponent<CoopTacticalFlashlightController>();

            Light spot = null;
            if (mainCam != null)
            {
                Transform existing = mainCam.transform.Find("PlayerFlashlight") ?? mainCam.transform.Find("TacticalFlashlightSpot");
                if (existing != null)
                    spot = existing.GetComponent<Light>();
            }
            if (spot == null)
                spot = flashlightCtrl.SpotLight;

            if (coneMat != null)
                flashlightCtrl.SetVolumetricConeMaterial(coneMat);

            using (var ctrlSo = new SerializedObject(flashlightCtrl))
            {
                SerializedProperty baseIntProp = ctrlSo.FindProperty("_baseIntensity");
                if (baseIntProp != null)
                    baseIntProp.floatValue = CoopTacticalFlashlightController.DefaultBaseIntensity;

                SerializedProperty bounceBaseProp = ctrlSo.FindProperty("_bounceBaseIntensity");
                if (bounceBaseProp != null)
                    bounceBaseProp.floatValue = CoopTacticalFlashlightController.DefaultBounceBaseIntensity;

                SerializedProperty bounceWallProp = ctrlSo.FindProperty("_bounceMaxWallBoostIntensity");
                if (bounceWallProp != null)
                    bounceWallProp.floatValue = CoopTacticalFlashlightController.DefaultBounceMaxWallBoostIntensity;

                SerializedProperty bounceRangeProp = ctrlSo.FindProperty("_bounceRangeMeters");
                if (bounceRangeProp != null)
                    bounceRangeProp.floatValue = CoopTacticalFlashlightController.DefaultBounceRangeMeters;

                SerializedProperty bounceOffsetProp = ctrlSo.FindProperty("_bounceForwardOffsetMeters");
                if (bounceOffsetProp != null)
                    bounceOffsetProp.floatValue = CoopTacticalFlashlightController.DefaultBounceForwardOffsetMeters;

                SerializedProperty coneIntProp = ctrlSo.FindProperty("_volumetricConeIntensity");
                if (coneIntProp != null)
                    coneIntProp.floatValue = CoopTacticalFlashlightController.DefaultConeBaseIntensity;

                ctrlSo.ApplyModifiedPropertiesWithoutUndo();
            }

            flashlightCtrl.Configure(mainCam, player, spot);
            if (spot != null)
            {
                spot.range = TacticalFlashlightDomain.HipRangeMeters;
                spot.spotAngle = TacticalFlashlightDomain.HipSpotAngleDegrees;
                spot.innerSpotAngle = TacticalFlashlightDomain.HipSpotAngleDegrees * 0.40f;
                spot.intensity = CoopTacticalFlashlightController.DefaultBaseIntensity;
                spot.color = new Color(1.0f, 0.953f, 0.871f, 1.0f); // #FFF3DE
                spot.shadows = LightShadows.Soft;
                spot.shadowBias = CoopTacticalFlashlightController.DefaultShadowBias;
                spot.shadowNormalBias = CoopTacticalFlashlightController.DefaultShadowNormalBias;
                spot.shadowNearPlane = CoopTacticalFlashlightController.DefaultShadowNearPlane;
                spot.cullingMask &= ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
                if (spot.GetComponent<UniversalAdditionalLightData>() == null)
                    spot.gameObject.AddComponent<UniversalAdditionalLightData>();
                EditorUtility.SetDirty(spot);
            }

            Light bounce = flashlightCtrl.BounceFillLight;
            if (bounce != null)
            {
                bounce.intensity = CoopTacticalFlashlightController.DefaultBounceBaseIntensity;
                bounce.range = CoopTacticalFlashlightController.DefaultBounceRangeMeters;
                bounce.transform.localPosition = new Vector3(0f, 0f, CoopTacticalFlashlightController.DefaultBounceForwardOffsetMeters);
                EditorUtility.SetDirty(bounce);
            }

            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.SolidColor;
                mainCam.backgroundColor = new Color(0.024f, 0.031f, 0.044f, 1f);
            }

            EditorUtility.SetDirty(flashlightCtrl);
            EditorUtility.SetDirty(player);
        }

        private static void ApplyScenePowerOffRenderSettings(Light directional)
        {
            ArenaLightingProfileSpec spec = ArenaLightingDomain.GetProfileSpec(ArenaLightingState.PowerOff);
            Color ambientColor = new Color(spec.AmbientColor.R, spec.AmbientColor.G, spec.AmbientColor.B, 1f);
            Color fogColor = new Color(spec.FogColor.R, spec.FogColor.G, spec.FogColor.B, 1f);

            RenderSettings.skybox = null;
            RenderSettings.reflectionIntensity = 0.20f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientIntensity = spec.AmbientIntensity;
            RenderSettings.ambientLight = ambientColor;
            RenderSettings.ambientSkyColor = ambientColor;
            RenderSettings.ambientEquatorColor = ambientColor * 0.68f;
            RenderSettings.ambientGroundColor = ambientColor * 0.35f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = spec.FogDensity;

            if (directional != null)
            {
                directional.intensity = spec.MoonlightIntensity;
                directional.color = new Color(spec.MoonlightColor.R, spec.MoonlightColor.G, spec.MoonlightColor.B, 1f);
                EditorUtility.SetDirty(directional);
            }
        }

        private static VolumeProfile CreateOrUpdateProfile(string assetPath, ArenaLightingState state)
        {
            ArenaLightingProfileSpec spec = ArenaLightingDomain.GetProfileSpec(state);
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(assetPath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = Path.GetFileNameWithoutExtension(assetPath);
                AssetDatabase.CreateAsset(profile, assetPath);
            }

            Tonemapping tonemapping = GetOrAddComponent<Tonemapping>(profile);
            tonemapping.active = true;
            tonemapping.mode.overrideState = true;
            tonemapping.mode.value = TonemappingMode.ACES;
            EditorUtility.SetDirty(tonemapping);

            ColorAdjustments colorAdjustments = GetOrAddComponent<ColorAdjustments>(profile);
            colorAdjustments.active = true;
            colorAdjustments.postExposure.overrideState = true;
            colorAdjustments.postExposure.value = spec.PostExposure;
            colorAdjustments.contrast.overrideState = true;
            colorAdjustments.contrast.value = spec.Contrast;
            colorAdjustments.saturation.overrideState = true;
            colorAdjustments.saturation.value = spec.Saturation;
            colorAdjustments.colorFilter.overrideState = true;
            colorAdjustments.colorFilter.value = new Color(spec.ColorFilter.R, spec.ColorFilter.G, spec.ColorFilter.B, 1f);
            EditorUtility.SetDirty(colorAdjustments);

            Vignette vignette = GetOrAddComponent<Vignette>(profile);
            vignette.active = true;
            vignette.color.overrideState = true;
            vignette.color.value = GetVignetteColor(state);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = spec.VignetteIntensity;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = spec.VignetteSmoothness;
            EditorUtility.SetDirty(vignette);

            Bloom bloom = GetOrAddComponent<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = spec.BloomThreshold;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = spec.BloomIntensity;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = spec.BloomScatter;
            bloom.highQualityFiltering.overrideState = true;
            bloom.highQualityFiltering.value = true;
            bloom.clamp.overrideState = true;
            bloom.clamp.value = 65472f;
            EditorUtility.SetDirty(bloom);

            SplitToning splitToning = GetOrAddComponent<SplitToning>(profile);
            splitToning.active = true;
            (Color shadows, Color highlights, float balance) = GetSplitToningSpec(state);
            splitToning.shadows.overrideState = true;
            splitToning.shadows.value = shadows;
            splitToning.highlights.overrideState = true;
            splitToning.highlights.value = highlights;
            splitToning.balance.overrideState = true;
            splitToning.balance.value = balance;
            EditorUtility.SetDirty(splitToning);

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static (Color Shadows, Color Highlights, float Balance) GetSplitToningSpec(ArenaLightingState state)
        {
            switch (state)
            {
                case ArenaLightingState.PowerOn:
                    return (new Color(0.13f, 0.18f, 0.24f, 1f), new Color(0.94f, 0.98f, 1.00f, 1f), 0f);
                case ArenaLightingState.Blackout:
                    return (new Color(0.09f, 0.12f, 0.19f, 1f), new Color(0.98f, 0.92f, 0.82f, 1f), -16f);
                case ArenaLightingState.Exfil:
                    return (new Color(0.09f, 0.16f, 0.14f, 1f), new Color(0.85f, 1.00f, 0.90f, 1f), -5f);
                case ArenaLightingState.PowerOff:
                default:
                    return (new Color(0.11f, 0.15f, 0.21f, 1f), new Color(1.00f, 0.93f, 0.84f, 1f), -12f);
            }
        }

        private static T GetOrAddComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T component) || component == null)
                component = profile.Add<T>(overrides: true);

            component.hideFlags = HideFlags.HideInHierarchy | HideFlags.HideInInspector;
            if (!AssetDatabase.Contains(component))
                AssetDatabase.AddObjectToAsset(component, profile);

            return component;
        }

        private static Color GetVignetteColor(ArenaLightingState state)
        {
            switch (state)
            {
                case ArenaLightingState.PowerOn:
                    return new Color(0.01f, 0.03f, 0.05f, 1f);
                case ArenaLightingState.Blackout:
                    return new Color(0.01f, 0.01f, 0.03f, 1f);
                case ArenaLightingState.Exfil:
                    return new Color(0.01f, 0.03f, 0.02f, 1f);
                case ArenaLightingState.PowerOff:
                default:
                    return new Color(0.01f, 0.02f, 0.04f, 1f);
            }
        }

        private static Light FindDirectionalLight()
        {
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                    return lights[i];
            }
            return null;
        }

        private static void EnsureDirectory(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
                return;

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
