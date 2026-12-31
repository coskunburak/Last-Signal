using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class S055_FullCoopLightingPipeline_PlayModeTests
    {
        private static readonly int IsFirstPersonId = Shader.PropertyToID("_IsFirstPerson");
        private static readonly int BeamClampUvMaxId = Shader.PropertyToID("_BeamClampUvMax");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly List<UnityEngine.Object> _cleanupObjects = new List<UnityEngine.Object>();

        private bool _origFog;
        private FogMode _origFogMode;
        private float _origFogDensity;
        private Color _origFogColor;
        private AmbientMode _origAmbientMode;
        private Color _origAmbientLight;
        private float _origAmbientIntensity;
        private Color _origAmbientSkyColor;
        private Color _origAmbientEquatorColor;
        private Color _origAmbientGroundColor;
        private float _origReflectionIntensity;

        [SetUp]
        public void SetUp()
        {
            _origFog = RenderSettings.fog;
            _origFogMode = RenderSettings.fogMode;
            _origFogDensity = RenderSettings.fogDensity;
            _origFogColor = RenderSettings.fogColor;
            _origAmbientMode = RenderSettings.ambientMode;
            _origAmbientLight = RenderSettings.ambientLight;
            _origAmbientIntensity = RenderSettings.ambientIntensity;
            _origAmbientSkyColor = RenderSettings.ambientSkyColor;
            _origAmbientEquatorColor = RenderSettings.ambientEquatorColor;
            _origAmbientGroundColor = RenderSettings.ambientGroundColor;
            _origReflectionIntensity = RenderSettings.reflectionIntensity;
        }

        [TearDown]
        public void TearDown()
        {
            RenderSettings.fog = _origFog;
            RenderSettings.fogMode = _origFogMode;
            RenderSettings.fogDensity = _origFogDensity;
            RenderSettings.fogColor = _origFogColor;
            RenderSettings.ambientMode = _origAmbientMode;
            RenderSettings.ambientLight = _origAmbientLight;
            RenderSettings.ambientIntensity = _origAmbientIntensity;
            RenderSettings.ambientSkyColor = _origAmbientSkyColor;
            RenderSettings.ambientEquatorColor = _origAmbientEquatorColor;
            RenderSettings.ambientGroundColor = _origAmbientGroundColor;
            RenderSettings.reflectionIntensity = _origReflectionIntensity;

            for (int i = _cleanupObjects.Count - 1; i >= 0; i--)
            {
                if (_cleanupObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_cleanupObjects[i]);
            }
            _cleanupObjects.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            if (obj != null)
                _cleanupObjects.Add(obj);
            return obj;
        }

        private struct PlayerFlashlightRigHarness
        {
            public GameObject Root;
            public Camera RigCamera;
            public Transform FpSocket;
            public Transform TpSocket;
            public CoopTacticalFlashlightController Controller;
            public CoopDualRigFlashlightRouter Router;
            public bool IsLocalOwner;
        }

        [UnityTest]
        public IEnumerator FourPlayerCoop_EnforcesExactShadowBounceDustAndConeBudgets()
        {
            CoopDualRigLayers.RefreshCache();

            var env = CreateEnvironmentRig("S055_FourPlayerCoop");
            var rigs = new PlayerFlashlightRigHarness[4];
            for (int i = 0; i < 4; i++)
            {
                bool isLocal = i == 0;
                rigs[i] = CreatePlayerFlashlightRig(
                    env.Root.transform,
                    $"S055_PlayerRig_{i}",
                    new Vector3(i * 4.0f, 1.6f, 0f),
                    isLocal,
                    isLocal ? env.BaseCamera : null);
                Assert.IsTrue(env.LightingController.RegisterPlayerFlashlight(rigs[i].Controller.SpotLight, isLocalPlayer: isLocal));
            }

            yield return null;

            LightingQualityPreset[] presets =
            {
                LightingQualityPreset.High,
                LightingQualityPreset.Medium,
                LightingQualityPreset.Low
            };

            var mpb = new MaterialPropertyBlock();

            for (int p = 0; p < presets.Length; p++)
            {
                LightingQualityPreset preset = presets[p];
                env.LightingController.ApplyQualityPreset(preset);

                int activeSpotCount = 0;
                int shadowCastingSpotCount = 0;
                int activeBounceCount = 0;
                int activeDustCount = 0;

                for (int i = 0; i < rigs.Length; i++)
                {
                    rigs[i].Controller.ApplyQualityPreset(preset);
                    rigs[i].Controller.TickFlashlight(1f / 60f);
                    rigs[i].Router.TickRouterImmediate();

                    Assert.AreEqual(1, rigs[i].Router.ActiveSpotLightCount, $"Player {i} must have strictly 1 active SpotLight on {preset}.");
                    activeSpotCount += rigs[i].Router.ActiveSpotLightCount;

                    if (rigs[i].Controller.SpotLight.shadows != LightShadows.None)
                        shadowCastingSpotCount++;

                    if (rigs[i].IsLocalOwner)
                    {
                        Assert.IsTrue(rigs[i].Router.IsFpConeActive, $"Local 1P cone must be active on {preset}.");
                        Assert.IsFalse(rigs[i].Router.IsTpConeActive, $"Local 3P cone must stay off on {preset}.");
                        rigs[i].Router.FpVolumetricCone.GetPropertyBlock(mpb);
                        Assert.AreEqual(1.0f, mpb.GetFloat(IsFirstPersonId), 0.01f);

                        if (preset == LightingQualityPreset.Low)
                        {
                            Assert.AreEqual(LightShadows.None, rigs[i].Controller.SpotLight.shadows);
                            Assert.IsFalse(rigs[i].Controller.IsBounceFillActive);
                            Assert.IsFalse(rigs[i].Controller.DustMotesPresenter.IsEmitting);
                            Assert.AreEqual(0, rigs[i].Controller.DustMotesPresenter.CurrentMaxParticles);
                        }
                        else
                        {
                            Assert.AreEqual(LightShadows.Soft, rigs[i].Controller.SpotLight.shadows);
                            Assert.IsTrue(rigs[i].Controller.IsBounceFillActive);
                            Assert.AreEqual(LightType.Point, rigs[i].Controller.BounceFillLight.type);
                            Assert.AreEqual(LightShadows.None, rigs[i].Controller.BounceFillLight.shadows);
                            Assert.IsTrue(rigs[i].Controller.DustMotesPresenter.IsEmitting);
                            Assert.Greater(rigs[i].Controller.DustMotesPresenter.CurrentMaxParticles, 0);
                            activeBounceCount++;
                            activeDustCount++;
                        }
                    }
                    else
                    {
                        Assert.AreEqual(LightShadows.None, rigs[i].Controller.SpotLight.shadows, $"Remote player {i} must never cast SpotLight shadows.");
                        Assert.IsFalse(rigs[i].Controller.IsBounceFillActive, $"Remote player {i} must never spawn a bounce PointLight.");
                        Assert.IsFalse(rigs[i].Controller.DustMotesPresenter.IsEmitting, $"Remote player {i} must never emit dust motes.");
                        Assert.AreEqual(0, rigs[i].Controller.DustMotesPresenter.CurrentMaxParticles);
                        Assert.IsFalse(rigs[i].Router.IsFpConeActive);
                        Assert.IsTrue(rigs[i].Router.IsTpConeActive);
                        rigs[i].Router.TpVolumetricCone.GetPropertyBlock(mpb);
                        Assert.AreEqual(0.0f, mpb.GetFloat(IsFirstPersonId), 0.01f);
                    }
                }

                Assert.AreEqual(4, activeSpotCount, $"Squad SpotLight count must be 4 on {preset}.");
                if (preset == LightingQualityPreset.Low)
                {
                    Assert.AreEqual(0, shadowCastingSpotCount);
                    Assert.AreEqual(0, activeBounceCount);
                    Assert.AreEqual(0, activeDustCount);
                }
                else
                {
                    Assert.AreEqual(1, shadowCastingSpotCount, $"Squad shadow-casting SpotLight budget must be 1 on {preset}.");
                    Assert.AreEqual(1, activeBounceCount);
                    Assert.AreEqual(1, activeDustCount);
                }
            }
        }

        [UnityTest]
        public IEnumerator IntegratedWallApproach_CouplesClampBounceViewModelFillAndDustSuppression()
        {
            CoopDualRigLayers.RefreshCache();

            var root = Track(new GameObject("S055_WallApproachRoot"));
            var camGo = new GameObject("S055_WallApproachCam");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.position = new Vector3(0f, 1.6f, 0f);
            camGo.transform.rotation = Quaternion.identity;
            Camera baseCam = camGo.AddComponent<Camera>();

            var vmRig = root.AddComponent<CoopViewModelCameraRig>();
            vmRig.Configure(baseCam, 90f);

            var fpSocket = new GameObject("FpSocket").transform;
            fpSocket.SetParent(camGo.transform, false);
            fpSocket.localPosition = new Vector3(0.145f, -0.132f, 0.48f);

            var tpSocket = new GameObject("TpSocket").transform;
            tpSocket.SetParent(root.transform, false);
            tpSocket.position = new Vector3(0.15f, 1.32f, 0.40f);

            var ctrl = root.AddComponent<CoopTacticalFlashlightController>();
            ctrl.Configure(baseCam);
            ctrl.ClearManualWallProximityOverride();

            var router = root.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(ctrl, ctrl.SpotLight, fpSocket, tpSocket);
            DualRigVisibilityPlan fpPlan = DualRigVisibilityDomain.Resolve(
                isLocalOwner: true,
                isThirdPersonDebugActive: false,
                isDeadOrSpectating: false,
                isFlashlightEnabled: true);
            router.ApplyVisibilityPlan(in fpPlan, isFlashlightEnabled: true);
            ctrl.ApplyQualityPreset(LightingQualityPreset.High);

            yield return null;

            // Open-corridor baseline
            for (int i = 0; i < 20; i++)
            {
                ctrl.TickFlashlight(1f / 60f);
                router.TickRouterImmediate();
            }

            float openBeamLen = ctrl.LastBeamClampOutput.ClampedLengthMeters;
            float openBounceIntensity = ctrl.BounceFillLight.intensity;
            float openVmFillIntensity = vmRig.ViewModelFillLight.intensity;
            Assert.Greater(openBeamLen, 7.5f);
            Assert.Greater(ctrl.DustMotesPresenter.CurrentEmissionRate, 0f);

            // Spawn concrete wall 1.40m ahead of fpSocket front face
            GameObject wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.name = "S055_CloseConcreteWall";
            wall.transform.position = new Vector3(0f, 1.6f, fpSocket.position.z + 1.40f + 0.25f);
            wall.transform.localScale = new Vector3(6f, 4f, 0.5f);
            Physics.SyncTransforms();

            for (int i = 0; i < 20; i++)
            {
                ctrl.TickFlashlight(1f / 60f);
                router.TickRouterImmediate();
            }

            var mpb = new MaterialPropertyBlock();
            router.FpVolumetricCone.GetPropertyBlock(mpb);
            float wallBeamLen = ctrl.LastBeamClampOutput.ClampedLengthMeters;
            float wallClampUv = mpb.GetFloat(BeamClampUvMaxId);
            float wallBounceIntensity = ctrl.BounceFillLight.intensity;
            float wallVmFillIntensity = vmRig.ViewModelFillLight.intensity;
            Color wallVmColor = vmRig.ViewModelFillLight.color;

            Assert.Less(wallBeamLen, 1.60f, "Beam must clamp ahead of the 1.4m wall.");
            Assert.Less(wallClampUv, 0.35f, "_BeamClampUvMax must retract proportionally.");
            Assert.Greater(wallBounceIntensity, openBounceIntensity, "Bounce PointLight intensity must boost near wall.");
            Assert.Greater(wallVmFillIntensity, 0.18f, "ViewModel fill light must surpass dark-corridor baseline.");
            Assert.Greater(wallVmFillIntensity, openVmFillIntensity);
            Assert.Greater(wallVmColor.r, wallVmColor.b, "ViewModel fill light must shift warm near wall.");
            Assert.AreEqual(0f, ctrl.DustMotesPresenter.CurrentEmissionRate, 0.001f, "Dust emission must drop to 0 near wall.");

            // Remove wall and verify smooth recovery
            UnityEngine.Object.DestroyImmediate(wall);
            Physics.SyncTransforms();

            for (int i = 0; i < 25; i++)
            {
                ctrl.TickFlashlight(0.025f);
                router.TickRouterImmediate();
            }

            Assert.Greater(ctrl.LastBeamClampOutput.ClampedLengthMeters, 7.80f, "Beam must smoothly recover to 8m open corridor.");
            Assert.Less(ctrl.BounceFillLight.intensity, wallBounceIntensity, "Bounce intensity must drop back toward open corridor.");
            Assert.Greater(ctrl.DustMotesPresenter.CurrentEmissionRate, 0f, "Dust emission must resume in open corridor.");
        }

        [UnityTest]
        public IEnumerator IntegratedStateCycle_EnforcesDarkAmbientDitheringViaScriptingAndPhotosensitiveSafety()
        {
            EnvironmentRigHarness env = CreateEnvironmentRig("S055_StateCycle");
            yield return null;

            Assert.IsTrue(env.BaseCamera.allowHDR);
            UniversalAdditionalCameraData camData = env.BaseCamera.GetUniversalAdditionalCameraData();
            Assert.IsNotNull(camData);
            Assert.IsTrue(camData.dithering);
            Assert.IsTrue(camData.stopNaN);
            Assert.AreEqual(AmbientMode.Trilight, RenderSettings.ambientMode);

            if (VolumeManager.instance != null && VolumeManager.instance.isInitialized)
            {
                Assert.IsTrue(env.LightingController.IsViaScriptingConfigured);
                int beforeSteady = env.LightingController.VolumeStackUpdateCount;
                for (int i = 0; i < 30; i++)
                    env.LightingController.TickLighting(1f / 60f);
                Assert.AreEqual(beforeSteady, env.LightingController.VolumeStackUpdateCount, "Steady-state ticks must trigger 0 volume polls.");
            }

            // 1. PowerOff
            env.LightingController.TransitionTo(ArenaLightingState.PowerOff, 0f);
            float powerOffAmbient = RenderSettings.ambientIntensity;
            float powerOffStalkerEye = env.LightingController.CurrentStalkerEyeMultiplier;

            // 2. PowerOn
            env.LightingController.TransitionTo(ArenaLightingState.PowerOn, 0.4f);
            for (int i = 0; i < 30; i++)
                env.LightingController.TickLighting(0.02f);
            Assert.AreEqual(ArenaLightingState.PowerOn, env.LightingController.CurrentState);
            float powerOnAmbient = RenderSettings.ambientIntensity;
            float powerOnFog = env.LightingController.CurrentFogDensity;
            float powerOnStalkerEye = env.LightingController.CurrentStalkerEyeMultiplier;

            // 3. Blackout (with photosensitive clamp)
            env.LightingController.ReducedMotionOrPhotosensitive = true;
            env.LightingController.TransitionTo(ArenaLightingState.Blackout, 0.4f);
            for (int i = 0; i < 30; i++)
            {
                env.LightingController.TickLighting(0.02f);
                Assert.GreaterOrEqual(env.LightingController.CurrentFlickerFactor, ArenaLightingDomain.PhotosensitiveBlackoutMinScale);
                Assert.LessOrEqual(env.LightingController.CurrentFlickerFactor, ArenaLightingDomain.PhotosensitiveBlackoutMaxScale);
            }
            Assert.AreEqual(ArenaLightingState.Blackout, env.LightingController.CurrentState);
            float blackoutAmbient = RenderSettings.ambientIntensity;
            float blackoutFog = env.LightingController.CurrentFogDensity;
            float blackoutStalkerEye = env.LightingController.CurrentStalkerEyeMultiplier;

            Assert.Less(blackoutAmbient, powerOffAmbient);
            Assert.Less(powerOffAmbient, powerOnAmbient);
            Assert.Greater(blackoutFog, powerOnFog);
            Assert.Greater(blackoutStalkerEye, powerOffStalkerEye);
            Assert.Greater(blackoutStalkerEye, powerOnStalkerEye);

            // 4. Exfil (with photosensitive clamp)
            env.LightingController.TransitionTo(ArenaLightingState.Exfil, 0f);
            for (int i = 0; i < 20; i++)
            {
                env.LightingController.TickLighting(0.05f);
                Assert.GreaterOrEqual(env.LightingController.CurrentExfilPulse, ArenaLightingDomain.PhotosensitiveExfilMinPulse);
                Assert.LessOrEqual(env.LightingController.CurrentExfilPulse, ArenaLightingDomain.PhotosensitiveExfilMaxPulse);
            }
            float exfilStalkerEye = env.LightingController.CurrentStalkerEyeMultiplier;
            Assert.Greater(blackoutStalkerEye, exfilStalkerEye);

            // 5. Return to PowerOff
            env.LightingController.TransitionTo(ArenaLightingState.PowerOff, 0f);
            Assert.AreEqual(ArenaLightingState.PowerOff, env.LightingController.CurrentState);
        }

        [UnityTest]
        public IEnumerator FullIntegratedStack_SteadyState60Frames_AllocatesZeroBytesPerFrame()
        {
            CoopDualRigLayers.RefreshCache();

            EnvironmentRigHarness env = CreateEnvironmentRig("S055_ZeroGcStack");
            var rigRoot = Track(new GameObject("S055_ZeroGcPlayerRig"));
            rigRoot.transform.position = new Vector3(0f, 1.6f, 0f);

            var vmRig = rigRoot.AddComponent<CoopViewModelCameraRig>();
            vmRig.Configure(env.BaseCamera, 90f);

            var fpSocket = new GameObject("FpSocket").transform;
            fpSocket.SetParent(env.BaseCamera.transform, false);
            fpSocket.localPosition = new Vector3(0.145f, -0.132f, 0.48f);

            var tpSocket = new GameObject("TpSocket").transform;
            tpSocket.SetParent(rigRoot.transform, false);
            tpSocket.localPosition = new Vector3(0.15f, -0.25f, 0.40f);

            var ctrl = rigRoot.AddComponent<CoopTacticalFlashlightController>();
            ctrl.Configure(env.BaseCamera);

            var router = rigRoot.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(ctrl, ctrl.SpotLight, fpSocket, tpSocket);
            DualRigVisibilityPlan fpPlan = DualRigVisibilityDomain.Resolve(true, false, false, true);
            router.ApplyVisibilityPlan(in fpPlan, isFlashlightEnabled: true);

            var flicker = rigRoot.AddComponent<CoopFlashlightFlickerController>();
            flicker.SetHealthRatio(0.25f);

            GameObject wall = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wall.name = "S055_ZeroGcWall";
            wall.transform.position = new Vector3(0f, 1.6f, 3.0f);
            wall.transform.localScale = new Vector3(6f, 4f, 0.5f);
            Physics.SyncTransforms();

            env.LightingController.RegisterPlayerFlashlight(ctrl.SpotLight, isLocalPlayer: true);
            env.LightingController.TransitionTo(ArenaLightingState.PowerOn, 0f);

            yield return null;

            for (int w = 0; w < 10; w++)
            {
                env.LightingController.TickLighting(1f / 60f);
                env.AtmosphereDirector.TickTransition(1f / 60f);
                ctrl.TickFlashlight(1f / 60f);
                router.TickRouterImmediate();
                flicker.TickFlicker(1f / 60f);
                vmRig.SetFlashlightBounceContribution(1f, ctrl.WallProximityBounceFactor);
                ctrl.DustMotesPresenter.SetState(true, 1f, ctrl.LastBeamClampOutput.ClampedLengthMeters, LightingQualityPreset.High);
            }

            yield return null;

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                env.LightingController.TickLighting(1f / 60f);
                env.AtmosphereDirector.TickTransition(1f / 60f);
                ctrl.TickFlashlight(1f / 60f);
                router.TickRouterImmediate();
                flicker.TickFlicker(1f / 60f);
                vmRig.SetFlashlightBounceContribution(1f, ctrl.WallProximityBounceFactor);
                ctrl.DustMotesPresenter.SetState(true, 1f, ctrl.LastBeamClampOutput.ClampedLengthMeters, LightingQualityPreset.High);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, afterBytes - beforeBytes, "Full integrated Co-op lighting stack must allocate 0 B/frame in steady state.");
        }

        [UnityTest]
        public IEnumerator CrossPlatformShaderAndAssetIntegrity_ZeroMissingScriptsZeroUnsupportedShaders()
        {
            yield return null;

            Shader coneShader = Shader.Find("LastSignal/FlashlightCone");
            Assert.IsNotNull(coneShader, "Shader 'LastSignal/FlashlightCone' must exist.");
            Assert.IsTrue(coneShader.isSupported, "Shader 'LastSignal/FlashlightCone' must be supported on active graphics API.");

#if UNITY_EDITOR
            Assert.IsFalse(ShaderUtil.ShaderHasError(coneShader), "LastSignal/FlashlightCone compiled with errors.");

            string[] coneMaterialPaths =
            {
                "Assets/LastSignal/Materials/M_FlashlightVolumetricBeam.mat",
                "Assets/LastSignal/Materials/M_FlashlightVolumetricCone.mat"
            };
            for (int i = 0; i < coneMaterialPaths.Length; i++)
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(coneMaterialPaths[i]);
                Assert.IsNotNull(mat, $"Missing material at {coneMaterialPaths[i]}.");
                Assert.AreEqual(coneShader, mat.shader, $"{coneMaterialPaths[i]} must use LastSignal/FlashlightCone.");
            }

            VolumeProfile defaultProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(
                "Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset");
            Assert.IsNotNull(defaultProfile);
            Assert.Greater(defaultProfile.components.Count, 0);
            for (int i = 0; i < defaultProfile.components.Count; i++)
            {
                VolumeComponent comp = defaultProfile.components[i];
                Assert.IsNotNull(comp, $"DefaultVolumeProfile.asset has null/missing component at index {i}.");
                string ns = comp.GetType().Namespace ?? string.Empty;
                Assert.IsFalse(ns.Contains("Tests"), $"Test VolumeComponent '{comp.GetType().Name}' leaked into DefaultVolumeProfile.asset.");
            }

            UniversalRenderPipelineAsset rpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
                "Assets/LastSignal/Settings/Rendering/PC_RPAsset.asset");
            Assert.IsNotNull(rpAsset);
            Assert.IsTrue(rpAsset.supportsHDR);
            Assert.GreaterOrEqual(rpAsset.shadowDistance, 70f);
            Assert.LessOrEqual(rpAsset.shadowDistance, 80f);

            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(
                "Assets/LastSignal/Settings/Rendering/PC_Renderer.asset");
            Assert.IsNotNull(rendererData);
            Assert.AreEqual(RenderingMode.ForwardPlus, rendererData.renderingMode);

            UnityEngine.Object[] rendererAssets = AssetDatabase.LoadAllAssetsAtPath("Assets/LastSignal/Settings/Rendering/PC_Renderer.asset");
            UnityEngine.Object ssaoFeature = null;
            for (int i = 0; i < rendererAssets.Length; i++)
            {
                if (rendererAssets[i] != null && rendererAssets[i].GetType().Name == "ScreenSpaceAmbientOcclusion")
                {
                    ssaoFeature = rendererAssets[i];
                    break;
                }
            }
            Assert.IsNotNull(ssaoFeature);
            using (var so = new SerializedObject(ssaoFeature))
            {
                Assert.IsTrue(so.FindProperty("m_Active").boolValue);
                SerializedProperty downsampleProp = so.FindProperty("m_Settings.Downsample");
                if (downsampleProp.propertyType == SerializedPropertyType.Boolean)
                    Assert.IsFalse(downsampleProp.boolValue);
                else
                    Assert.AreEqual(0, downsampleProp.intValue);
                Assert.GreaterOrEqual(so.FindProperty("m_Settings.Intensity").floatValue, 0.90f);
            }
#endif
        }

        private struct EnvironmentRigHarness
        {
            public GameObject Root;
            public Camera BaseCamera;
            public CoopLightingController LightingController;
            public CoopVolumetricAtmosphereDirector AtmosphereDirector;
            public Renderer[] StalkerEyeRenderers;
        }

        private EnvironmentRigHarness CreateEnvironmentRig(string namePrefix)
        {
            var root = Track(new GameObject(namePrefix + "_EnvRoot"));

            var camGo = new GameObject(namePrefix + "_BaseCamera");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.position = new Vector3(0f, 1.6f, 0f);
            Camera baseCam = camGo.AddComponent<Camera>();

            var moonGo = new GameObject(namePrefix + "_Moon");
            moonGo.transform.SetParent(root.transform, false);
            Light moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Sprites/Default");
            Material mat = Track(new Material(litShader));
            mat.EnableKeyword("_EMISSION");

            var eyeRenderers = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Cube);
                eye.name = namePrefix + "_Eye_" + i;
                eye.transform.SetParent(root.transform, false);
                Renderer rend = eye.GetComponent<Renderer>();
                rend.sharedMaterial = mat;
                var initBlock = new MaterialPropertyBlock();
                initBlock.SetColor(EmissionColorId, Color.cyan);
                rend.SetPropertyBlock(initBlock);
                eyeRenderers[i] = rend;
            }

            var stateVolumes = new Volume[4];
            for (int i = 0; i < 4; i++)
            {
                var volGo = new GameObject(namePrefix + "_StateVol_" + (ArenaLightingState)i);
                volGo.transform.SetParent(root.transform, false);
                Volume vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.priority = 100f + i;
                VolumeProfile profile = Track(ScriptableObject.CreateInstance<VolumeProfile>());
                ColorAdjustments ca = profile.Add<ColorAdjustments>(overrides: true);
                ca.postExposure.overrideState = true;
                ca.postExposure.value = ArenaLightingDomain.GetProfileSpec((ArenaLightingState)i).PostExposure;
                vol.sharedProfile = profile;
                vol.weight = i == 0 ? 1f : 0f;
                stateVolumes[i] = vol;
            }

            var atmGo = new GameObject(namePrefix + "_Atmosphere");
            atmGo.transform.SetParent(root.transform, false);
            Volume atmVol = atmGo.AddComponent<Volume>();
            atmVol.isGlobal = true;
            VolumeProfile atmProfile = Track(ScriptableObject.CreateInstance<VolumeProfile>());
            atmVol.sharedProfile = atmProfile;
            CoopVolumetricAtmosphereDirector director = atmGo.AddComponent<CoopVolumetricAtmosphereDirector>();
            director.ConfigureVolume(atmVol, ensureFogOverride: true);

            CoopLightingController lightingCtrl = root.AddComponent<CoopLightingController>();
            lightingCtrl.ConfigureRig(
                baseCam,
                moon,
                Array.Empty<Light>(),
                Array.Empty<Renderer>(),
                Array.Empty<Light>(),
                Array.Empty<Renderer>(),
                stateVolumes,
                director);
            lightingCtrl.SetStalkerEyeRenderers(eyeRenderers);

            return new EnvironmentRigHarness
            {
                Root = root,
                BaseCamera = baseCam,
                LightingController = lightingCtrl,
                AtmosphereDirector = director,
                StalkerEyeRenderers = eyeRenderers
            };
        }

        private PlayerFlashlightRigHarness CreatePlayerFlashlightRig(
            Transform parent,
            string rigName,
            Vector3 worldPosition,
            bool isLocalOwner,
            Camera sharedCamera)
        {
            var rigGo = new GameObject(rigName);
            rigGo.transform.SetParent(parent, false);
            rigGo.transform.position = worldPosition;

            Camera rigCam = sharedCamera;
            if (rigCam == null)
            {
                var camGo = new GameObject(rigName + "_AimCam");
                camGo.transform.SetParent(rigGo.transform, false);
                rigCam = camGo.AddComponent<Camera>();
                rigCam.enabled = false;
            }

            var fpSocket = new GameObject("FpSocket").transform;
            fpSocket.SetParent(rigCam.transform, false);
            fpSocket.localPosition = new Vector3(0.145f, -0.132f, 0.48f);

            var tpSocket = new GameObject("TpSocket").transform;
            tpSocket.SetParent(rigGo.transform, false);
            tpSocket.localPosition = new Vector3(0.15f, -0.25f, 0.40f);

            var ctrl = rigGo.AddComponent<CoopTacticalFlashlightController>();
            ctrl.SetRemotePlayerMode(!isLocalOwner);
            ctrl.Configure(rigCam);

            var router = rigGo.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(ctrl, ctrl.SpotLight, fpSocket, tpSocket);
            DualRigVisibilityPlan plan = DualRigVisibilityDomain.Resolve(
                isLocalOwner: isLocalOwner,
                isThirdPersonDebugActive: false,
                isDeadOrSpectating: false,
                isFlashlightEnabled: true);
            router.ApplyVisibilityPlan(in plan, isFlashlightEnabled: true);
            router.SetRemoteAvatarMode(!isLocalOwner);

            return new PlayerFlashlightRigHarness
            {
                Root = rigGo,
                RigCamera = rigCam,
                FpSocket = fpSocket,
                TpSocket = tpSocket,
                Controller = ctrl,
                Router = router,
                IsLocalOwner = isLocalOwner
            };
        }
    }
}
