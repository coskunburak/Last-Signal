using System;
using System.Collections;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using LastSignal.Rendering;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class UrpLightingParityAuditTests
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private GameObject _rootGo;
        private GameObject _cameraGo;
        private Camera _camera;
        private GameObject _moonGo;
        private Light _moonLight;
        private Light[] _floodlights;
        private Renderer[] _floodlightFixtures;
        private Light[] _exfilLights;
        private Renderer[] _exfilRenderers;
        private Renderer[] _stalkerEyeRenderers;
        private Volume[] _stateVolumes;
        private VolumeProfile[] _stateProfiles;
        private Volume _volumetricVolume;
        private VolumeProfile _volumetricProfile;
        private CoopVolumetricAtmosphereDirector _atmosphereDirector;
        private CoopLightingController _controller;
        private Material _sharedTestLitMat;

        private Light[] _playerFlashlights;
        private GameObject[] _playerFlashlightObjects;

        private bool _origFog;
        private float _origFogDensity;
        private Color _origFogColor;
        private Color _origAmbientLight;
        private float _origAmbientIntensity;

        [SetUp]
        public void SetUp()
        {
            _origFog = RenderSettings.fog;
            _origFogDensity = RenderSettings.fogDensity;
            _origFogColor = RenderSettings.fogColor;
            _origAmbientLight = RenderSettings.ambientLight;
            _origAmbientIntensity = RenderSettings.ambientIntensity;

            Shader urpLit = RenderPipelineAdapter.FindStandardLitShader();
            _sharedTestLitMat = new Material(urpLit != null ? urpLit : Shader.Find("Sprites/Default"));
            _sharedTestLitMat.EnableKeyword("_EMISSION");

            _rootGo = new GameObject("S033_LightingAuditRoot");
            _cameraGo = new GameObject("S033_AuditCamera");
            _cameraGo.transform.SetParent(_rootGo.transform, false);
            _camera = _cameraGo.AddComponent<Camera>();

            _moonGo = new GameObject("S033_DirectionalMoon");
            _moonGo.transform.SetParent(_rootGo.transform, false);
            _moonLight = _moonGo.AddComponent<Light>();
            _moonLight.type = LightType.Directional;
            _moonLight.intensity = 0.32f;

            _floodlights = new Light[2];
            _floodlightFixtures = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                var flGo = new GameObject("S033_Floodlight_" + i);
                flGo.transform.SetParent(_rootGo.transform, false);
                Light fl = flGo.AddComponent<Light>();
                fl.type = LightType.Spot;
                fl.intensity = 45f;
                _floodlights[i] = fl;

                GameObject fixtureGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                fixtureGo.name = "S033_FloodlightFixture_" + i;
                fixtureGo.transform.SetParent(flGo.transform, false);
                Renderer rend = fixtureGo.GetComponent<Renderer>();
                rend.sharedMaterial = _sharedTestLitMat;
                _floodlightFixtures[i] = rend;
            }

            _exfilLights = new Light[1];
            _exfilRenderers = new Renderer[1];
            var exfilGo = new GameObject("S033_ExfilBeacon_0");
            exfilGo.transform.SetParent(_rootGo.transform, false);
            Light exfilLight = exfilGo.AddComponent<Light>();
            exfilLight.type = LightType.Point;
            exfilLight.intensity = 4.5f;
            _exfilLights[0] = exfilLight;

            GameObject exfilMesh = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            exfilMesh.name = "S033_ExfilBeaconMesh_0";
            exfilMesh.transform.SetParent(exfilGo.transform, false);
            Renderer exfilRend = exfilMesh.GetComponent<Renderer>();
            exfilRend.sharedMaterial = _sharedTestLitMat;
            _exfilRenderers[0] = exfilRend;

            _stalkerEyeRenderers = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject eyeGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                eyeGo.name = "S033_StalkerEye_" + i;
                eyeGo.transform.SetParent(_rootGo.transform, false);
                Renderer eyeRend = eyeGo.GetComponent<Renderer>();
                eyeRend.sharedMaterial = _sharedTestLitMat;
                _stalkerEyeRenderers[i] = eyeRend;
            }

            _stateVolumes = new Volume[4];
            _stateProfiles = new VolumeProfile[4];
            for (int i = 0; i < 4; i++)
            {
                var volGo = new GameObject("S033_StateVolume_" + (ArenaLightingState)i);
                volGo.transform.SetParent(_rootGo.transform, false);
                Volume vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.priority = 100f + i;
                VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
                ColorAdjustments ca = profile.Add<ColorAdjustments>(overrides: true);
                ArenaLightingProfileSpec spec = ArenaLightingDomain.GetProfileSpec((ArenaLightingState)i);
                ca.postExposure.overrideState = true;
                ca.postExposure.value = spec.PostExposure;
                vol.sharedProfile = profile;
                vol.weight = i == 0 ? 1f : 0f;
                _stateVolumes[i] = vol;
                _stateProfiles[i] = profile;
            }

            var atmGo = new GameObject("S033_VolumetricAtmosphere");
            atmGo.transform.SetParent(_rootGo.transform, false);
            _volumetricVolume = atmGo.AddComponent<Volume>();
            _volumetricVolume.isGlobal = true;
            _volumetricProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _volumetricVolume.sharedProfile = _volumetricProfile;
            _atmosphereDirector = atmGo.AddComponent<CoopVolumetricAtmosphereDirector>();
            _atmosphereDirector.ConfigureVolume(_volumetricVolume, ensureFogOverride: true);

            _controller = _rootGo.AddComponent<CoopLightingController>();
            _controller.ConfigureRig(
                _camera,
                _moonLight,
                _floodlights,
                _floodlightFixtures,
                _exfilLights,
                _exfilRenderers,
                _stateVolumes,
                _atmosphereDirector);
            _controller.SetStalkerEyeRenderers(_stalkerEyeRenderers);

            _playerFlashlights = new Light[ArenaLightingDomain.MaxPlayerFlashlights];
            _playerFlashlightObjects = new GameObject[ArenaLightingDomain.MaxPlayerFlashlights];
            for (int i = 0; i < ArenaLightingDomain.MaxPlayerFlashlights; i++)
            {
                var pGo = new GameObject("S033_PlayerFlashlight_" + i);
                pGo.transform.SetParent(_rootGo.transform, false);
                Light spot = pGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.intensity = i == 0 ? 42f : 18f;
                spot.range = i == 0 ? 28f : 24f;
                spot.spotAngle = i == 0 ? 48f : 46f;
                pGo.AddComponent<UniversalAdditionalLightData>();
                _playerFlashlights[i] = spot;
                _playerFlashlightObjects[i] = pGo;
            }
        }

        [TearDown]
        public void TearDown()
        {
            RenderSettings.fog = _origFog;
            RenderSettings.fogDensity = _origFogDensity;
            RenderSettings.fogColor = _origFogColor;
            RenderSettings.ambientLight = _origAmbientLight;
            RenderSettings.ambientIntensity = _origAmbientIntensity;

            if (_rootGo != null)
                UnityEngine.Object.DestroyImmediate(_rootGo);
            if (_stateProfiles != null)
            {
                for (int i = 0; i < _stateProfiles.Length; i++)
                {
                    if (_stateProfiles[i] != null)
                        UnityEngine.Object.DestroyImmediate(_stateProfiles[i]);
                }
            }
            if (_volumetricProfile != null)
                UnityEngine.Object.DestroyImmediate(_volumetricProfile);
            if (_sharedTestLitMat != null)
                UnityEngine.Object.DestroyImmediate(_sharedTestLitMat);
        }

        [UnityTest]
        public IEnumerator UrpCamera_ConfiguresVolumeFrameworkUpdateMode_ViaScripting_AndSkipsSteadyPolls()
        {
            yield return null;

            bool adapterConfigured = RenderPipelineAdapter.ConfigureCameraVolumeViaScripting(_camera, _camera.transform);
            bool controllerBound = _controller.BindCameraForViaScripting(_camera, _camera.transform);

            if (VolumeManager.instance != null && VolumeManager.instance.isInitialized)
            {
                Assert.IsTrue(adapterConfigured);
                Assert.IsTrue(controllerBound);
                Assert.IsTrue(RenderPipelineAdapter.IsCameraVolumeViaScripting(_camera));
                Assert.IsTrue(_controller.IsViaScriptingConfigured);
            }

            _controller.TransitionTo(ArenaLightingState.PowerOn, 0.5f);
            int beforeTransitionUpdates = _controller.VolumeStackUpdateCount;
            for (int i = 0; i < 40; i++)
                _controller.TickLighting(0.02f);

            int afterTransitionUpdates = _controller.VolumeStackUpdateCount;
            Assert.IsFalse(_controller.IsTransitioning);
            if (VolumeManager.instance != null && VolumeManager.instance.isInitialized)
                Assert.Greater(afterTransitionUpdates, beforeTransitionUpdates);

            for (int i = 0; i < 30; i++)
                _controller.TickLighting(0.016f);

            Assert.AreEqual(
                afterTransitionUpdates,
                _controller.VolumeStackUpdateCount,
                "Steady-state frames must NOT trigger ViaScripting volume stack updates.");
        }

        [UnityTest]
        public IEnumerator CoopLightingController_SmoothlyTransitions_AcrossAllFourArenaLightingStates()
        {
            yield return null;

            _controller.TransitionTo(ArenaLightingState.PowerOff, 0f);
            Assert.AreEqual(ArenaLightingState.PowerOff, _controller.CurrentState);
            Assert.AreEqual(0f, _controller.CurrentFloodlightScale, 0.001f);
            Assert.IsFalse(_floodlights[0].enabled);

            _controller.TransitionTo(ArenaLightingState.PowerOn, 1.0f);
            Assert.IsTrue(_controller.IsTransitioning);
            _controller.TickLighting(0.5f);
            Assert.Greater(_controller.CurrentFloodlightScale, 0.1f);
            Assert.Less(_controller.CurrentFloodlightScale, 0.99f);
            Assert.Greater(_controller.GetStateVolumeWeight(ArenaLightingState.PowerOn), 0.1f);

            _controller.TickLighting(0.6f);
            Assert.IsFalse(_controller.IsTransitioning);
            Assert.AreEqual(ArenaLightingState.PowerOn, _controller.CurrentState);
            Assert.AreEqual(1.0f, _controller.CurrentFloodlightScale, 0.001f);
            Assert.AreEqual(1.0f, _controller.GetStateVolumeWeight(ArenaLightingState.PowerOn), 0.001f);
            Assert.IsTrue(_floodlights[0].enabled);
            float powerOnStalkerEyeMult = _controller.CurrentStalkerEyeMultiplier;
            float powerOnFogDensity = _controller.CurrentFogDensity;

            _controller.ReducedMotionOrPhotosensitive = true;
            _controller.TransitionTo(ArenaLightingState.Blackout, 0.5f);
            for (int i = 0; i < 30; i++)
            {
                _controller.TickLighting(0.025f);
                Assert.GreaterOrEqual(_controller.CurrentFlickerFactor, ArenaLightingDomain.PhotosensitiveBlackoutMinScale);
                Assert.LessOrEqual(_controller.CurrentFlickerFactor, ArenaLightingDomain.PhotosensitiveBlackoutMaxScale);
            }

            Assert.AreEqual(ArenaLightingState.Blackout, _controller.CurrentState);
            Assert.Greater(_controller.CurrentFogDensity, powerOnFogDensity);
            Assert.Greater(_controller.CurrentStalkerEyeMultiplier, powerOnStalkerEyeMult);

            _controller.ReducedMotionOrPhotosensitive = false;
            _controller.TransitionTo(ArenaLightingState.Exfil, 0f);
            Assert.AreEqual(ArenaLightingState.Exfil, _controller.CurrentState);
            Assert.IsTrue(_exfilLights[0].enabled);
            Assert.Greater(_exfilLights[0].intensity, 0f);

            _controller.ReducedMotionOrPhotosensitive = true;
            for (int i = 0; i < 20; i++)
            {
                _controller.TickLighting(0.05f);
                Assert.GreaterOrEqual(_controller.CurrentExfilPulse, ArenaLightingDomain.PhotosensitiveExfilMinPulse);
                Assert.LessOrEqual(_controller.CurrentExfilPulse, ArenaLightingDomain.PhotosensitiveExfilMaxPulse);
            }
        }

        [UnityTest]
        public IEnumerator DynamicEmissiveUpdates_UseMaterialPropertyBlock_WithoutCloningSharedMaterial()
        {
            yield return null;

            var verifyBlock = new MaterialPropertyBlock();
            ArenaLightingState[] sequence =
            {
                ArenaLightingState.PowerOff,
                ArenaLightingState.PowerOn,
                ArenaLightingState.Blackout,
                ArenaLightingState.Exfil
            };

            for (int i = 0; i < sequence.Length; i++)
            {
                _controller.TransitionTo(sequence[i], 0f);
                _controller.TickLighting(0.016f);

                Assert.IsTrue(ReferenceEquals(_sharedTestLitMat, _floodlightFixtures[0].sharedMaterial));
                Assert.IsTrue(ReferenceEquals(_sharedTestLitMat, _exfilRenderers[0].sharedMaterial));
                Assert.IsTrue(ReferenceEquals(_sharedTestLitMat, _stalkerEyeRenderers[0].sharedMaterial));
            }

            _controller.TransitionTo(ArenaLightingState.Blackout, 0f);
            _stalkerEyeRenderers[0].GetPropertyBlock(verifyBlock);
            Color blackoutEyeEmission = verifyBlock.GetColor(EmissionColorId);

            _controller.TransitionTo(ArenaLightingState.PowerOn, 0f);
            _stalkerEyeRenderers[0].GetPropertyBlock(verifyBlock);
            Color powerOnEyeEmission = verifyBlock.GetColor(EmissionColorId);

            Assert.Greater(blackoutEyeEmission.maxColorComponent, powerOnEyeEmission.maxColorComponent);

            _floodlightFixtures[0].GetPropertyBlock(verifyBlock);
            Color floodlightEmission = verifyBlock.GetColor(EmissionColorId);
            Assert.Greater(floodlightEmission.b, 0.5f);
        }

        [UnityTest]
        public IEnumerator FourPlayerFlashlights_MaintainCrossQualityInvariant_AcrossLowMediumHigh()
        {
            yield return null;

            for (int i = 0; i < _playerFlashlights.Length; i++)
                Assert.IsTrue(_controller.RegisterPlayerFlashlight(_playerFlashlights[i], isLocalPlayer: i == 0));

            Assert.AreEqual(ArenaLightingDomain.MaxPlayerFlashlights, _controller.RegisteredFlashlightCount);

            LightingQualityPreset[] presets =
            {
                LightingQualityPreset.Low,
                LightingQualityPreset.Medium,
                LightingQualityPreset.High
            };

            for (int p = 0; p < presets.Length; p++)
            {
                _controller.ApplyQualityPreset(presets[p]);
                for (int i = 0; i < _playerFlashlights.Length; i++)
                {
                    Light spot = _playerFlashlights[i];
                    Assert.IsTrue(spot.enabled, $"Flashlight {i} must stay enabled on {presets[p]}.");
                    Assert.Greater(spot.intensity, 0f, $"Flashlight {i} intensity must stay > 0 on {presets[p]}.");
                    Assert.GreaterOrEqual(spot.range, 24f);
                    Assert.Greater(spot.spotAngle, 0f);
                }

                if (presets[p] == LightingQualityPreset.Low)
                {
                    Assert.AreEqual(LightShadows.None, _playerFlashlights[0].shadows);
                    Assert.IsFalse(_atmosphereDirector.IsFogEnabled);
                }
                else
                {
                    Assert.AreEqual(LightShadows.Soft, _playerFlashlights[0].shadows);
                    Assert.AreEqual(LightShadows.None, _playerFlashlights[1].shadows);
                    Assert.IsTrue(_atmosphereDirector.IsFogEnabled);
                }
            }
        }

        [UnityTest]
        public IEnumerator SteadyStateAndActiveTransitions_AllocateZeroBytesPerFrame()
        {
            yield return null;

            _controller.TransitionTo(ArenaLightingState.PowerOn, 0f);
            for (int i = 0; i < 10; i++)
                _controller.TickLighting(0.016f);

            yield return null;

            long beforeSteady = GC.GetTotalMemory(false);
            for (int i = 0; i < 60; i++)
                _controller.TickLighting(0.016f);
            long afterSteady = GC.GetTotalMemory(false);
            Assert.AreEqual(0L, afterSteady - beforeSteady, "Steady-state lighting tick must allocate 0 B/frame.");

            _controller.TransitionTo(ArenaLightingState.Blackout, 2.0f);
            _controller.TickLighting(0.016f);
            yield return null;

            long beforeTransition = GC.GetTotalMemory(false);
            for (int i = 0; i < 60; i++)
                _controller.TickLighting(0.016f);
            long afterTransition = GC.GetTotalMemory(false);
            Assert.AreEqual(0L, afterTransition - beforeTransition, "Active lighting transition & blackout flicker must allocate 0 B/frame.");
        }

        [UnityTest]
        public IEnumerator EmergencySconces_RemainActiveInPowerOff_BoostInPowerOn_AndAllocateZeroBytes()
        {
            yield return null;

            var sconceLights = new Light[2];
            var sconceRenderers = new Renderer[2];
            for (int i = 0; i < 2; i++)
            {
                var sconceGo = new GameObject("S033_TestEmergencySconce_" + i);
                sconceGo.transform.SetParent(_rootGo.transform, false);
                Light pt = sconceGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.shadows = LightShadows.None;
                pt.range = 6f;
                pt.intensity = 1.8f;
                sconceLights[i] = pt;

                GameObject bulbGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                bulbGo.transform.SetParent(sconceGo.transform, false);
                Renderer bulbRend = bulbGo.GetComponent<Renderer>();
                bulbRend.sharedMaterial = _sharedTestLitMat;
                sconceRenderers[i] = bulbRend;
            }

            _controller.ConfigureEmergencySconces(sconceLights, sconceRenderers);
            Assert.AreEqual(2, _controller.EmergencySconceCount);

            _controller.TransitionTo(ArenaLightingState.PowerOff, 0f);
            yield return null;

            Assert.AreEqual(AmbientMode.Trilight, RenderSettings.ambientMode);
            for (int i = 0; i < sconceLights.Length; i++)
            {
                Assert.IsTrue(sconceLights[i].enabled, "Emergency sconce must stay enabled during POWER: OFFLINE.");
                Assert.AreEqual(LightShadows.None, sconceLights[i].shadows, "Emergency sconce must remain non-shadow-casting.");
                Assert.Greater(sconceLights[i].intensity, 0f);
            }

            float powerOffIntensity = sconceLights[0].intensity;

            _controller.TransitionTo(ArenaLightingState.PowerOn, 0f);
            yield return null;

            Assert.AreEqual(AmbientMode.Trilight, RenderSettings.ambientMode);
            Assert.IsTrue(sconceLights[0].enabled);
            Assert.Greater(sconceLights[0].intensity, powerOffIntensity, "Emergency sconces should boost cleanly when facility power comes online.");

            for (int i = 0; i < 10; i++)
                _controller.TickLighting(1f / 60f);

            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                _controller.TickLighting(1f / 60f);
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before, "Emergency sconce steady-state tick must allocate 0 B/frame.");
        }

        [UnityTest]
        public IEnumerator ProductionAndS033VolumeProfiles_ConfigureAcesTonemappingAndBloom()
        {
            yield return null;

#if UNITY_EDITOR
            string[] profilePaths =
            {
                "Assets/LastSignal/Settings/Rendering/LightingProfiles/V_AshCreek_Production.asset",
                "Assets/LastSignal/Settings/Rendering/LightingProfiles/VP_S033_PowerOff.asset",
                "Assets/LastSignal/Settings/Rendering/LightingProfiles/VP_S033_Blackout.asset"
            };

            for (int i = 0; i < profilePaths.Length; i++)
            {
                VolumeProfile profile = UnityEditor.AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePaths[i]);
                Assert.IsNotNull(profile, $"Missing URP VolumeProfile at {profilePaths[i]}.");
                Assert.IsTrue(profile.TryGet(out Tonemapping tonemapping) && tonemapping.active, "Tonemapping must be active.");
                Assert.IsTrue(tonemapping.mode.overrideState && tonemapping.mode.value == TonemappingMode.ACES, "Tonemapping must use ACES.");
                Assert.IsTrue(profile.TryGet(out Bloom bloom) && bloom.active, "Bloom must be active.");
                Assert.IsTrue(bloom.intensity.overrideState && bloom.intensity.value > 0.1f, "Bloom intensity must be configured.");
                Assert.IsTrue(profile.TryGet(out Vignette vignette) && vignette.active, "Vignette must be active.");
            }
#endif
        }
    }
}
