using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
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
    public sealed class CoopViewModelAdsPlayModeTests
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
        public IEnumerator ThemeCatalog_ResolvesAllSevenFirearmsAndCrowbarProxy_WithLayer29RigAndNoColliders()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null, "CoopPolygonThemeCatalog.asset must exist.");

            string[] expectedIds =
            {
                "wpn_m9_9mm",
                "wpn_357_revolver",
                "wpn_compact_45",
                "wpn_m870_pump",
                "wpn_ar556_carbine",
                "wpn_mk14_scout",
                "wpn_arc_disruptor",
                "wpn_crowbar_melee"
            };

            for (int i = 0; i < expectedIds.Length; i++)
            {
                GameObject prefab = catalog.GetWeaponViewModel(new WeaponId(expectedIds[i]));
                Assert.That(prefab, Is.Not.Null, $"Expected ViewModel prefab for {expectedIds[i]}");

                GameObject instance = UnityEngine.Object.Instantiate(prefab);
                _spawned.Add(instance);

                var rig = instance.GetComponent<CoopWeaponViewModelRig>();
                Assert.That(rig, Is.Not.Null, $"Missing CoopWeaponViewModelRig on {expectedIds[i]}");
                Assert.That(rig.MuzzleSocket, Is.Not.Null, $"Missing MuzzleSocket on {expectedIds[i]}");
                Assert.That(rig.EjectionPort, Is.Not.Null, $"Missing EjectionPort on {expectedIds[i]}");
                Assert.That(rig.AdsSightAnchor, Is.Not.Null, $"Missing AdsSightAnchor on {expectedIds[i]}");

                Transform[] allTransforms = instance.GetComponentsInChildren<Transform>(true);
                for (int t = 0; t < allTransforms.Length; t++)
                {
                    Assert.That(
                        allTransforms[t].gameObject.layer,
                        Is.EqualTo(CoopWeaponViewModelRig.ViewModelLayer),
                        $"Child '{allTransforms[t].name}' on {expectedIds[i]} must be on Layer 29.");
                }

                Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
                Assert.That(colliders.Length, Is.EqualTo(0), $"ViewModel {expectedIds[i]} must not contain colliders.");

                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers.Length, Is.GreaterThan(0), $"ViewModel {expectedIds[i]} must have at least one Renderer.");
                for (int r = 0; r < renderers.Length; r++)
                {
                    Assert.That(renderers[r].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off),
                        $"Renderer '{renderers[r].name}' on {expectedIds[i]} must disable shadow casting.");
                    Assert.That(renderers[r].receiveShadows, Is.False,
                        $"Renderer '{renderers[r].name}' on {expectedIds[i]} must not receive shadows.");
                    Assert.That(renderers[r].allowOcclusionWhenDynamic, Is.False,
                        $"Renderer '{renderers[r].name}' on {expectedIds[i]} must disable dynamic occlusion.");

                    Material[] mats = renderers[r].sharedMaterials;
                    Assert.That(mats != null && mats.Length > 0, Is.True,
                        $"Renderer '{renderers[r].name}' on {expectedIds[i]} must have materials.");
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Assert.That(mats[m], Is.Not.Null,
                            $"Renderer '{renderers[r].name}' slot {m} on {expectedIds[i]} has null material.");
                        Assert.That(mats[m].shader, Is.Not.Null,
                            $"Renderer '{renderers[r].name}' slot {m} on {expectedIds[i]} has null shader.");
                        Assert.That(mats[m].shader.name, Is.Not.EqualTo("Hidden/InternalErrorShader"),
                            $"Renderer '{renderers[r].name}' slot {m} on {expectedIds[i]} has pink error shader.");
                    }
                }
            }
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator FirstPersonWeaponGrip_AlignsAdsSightAnchorAcross75To105Fov_AndDeadEyeAccelerates070x()
        {
            var root = new GameObject("TestGripRig");
            _spawned.Add(root);

            var camGo = new GameObject("BaseCamera");
            camGo.transform.SetParent(root.transform, false);
            var baseCam = camGo.AddComponent<Camera>();

            var camRig = root.AddComponent<CoopViewModelCameraRig>();
            camRig.Configure(baseCam, 90f);

            var weaponHolder = new GameObject("WeaponHolder");
            weaponHolder.transform.SetParent(camGo.transform, false);

            var vmGo = new GameObject("VM_Test");
            vmGo.transform.SetParent(weaponHolder.transform, false);

            var sightAnchor = new GameObject("AdsSightAnchor");
            sightAnchor.transform.SetParent(vmGo.transform, false);
            sightAnchor.transform.localPosition = new Vector3(0.03f, 0.08f, -0.05f);
            sightAnchor.transform.localRotation = Quaternion.Euler(1.5f, -1.0f, 0f);

            var rig = vmGo.AddComponent<CoopWeaponViewModelRig>();
            rig.AdsSightAnchor = sightAnchor.transform;
            rig.AdsSightDistance = 0.24f;
            rig.HipPositionOffset = new Vector3(0.20f, -0.18f, 0.42f);
            rig.BaseViewScale = Vector3.one;

            var grip = root.AddComponent<CoopFirstPersonWeaponGrip>();
            var ballistics = new WeaponBallisticsSpec(
                new WeaponId("wpn_test"), 1.5f, 0.3f, 1.0f, 0.3f, 8.0f, 80f, 1, 0, 0.20f);

            // Dead-Eye 0.70x acceleration check
            grip.BindRig(rig, ballistics.WeaponId, ballistics, weaponHolder.transform);
            grip.TickPose(0.10f, Vector3.zero, true, false, true, false, hasDeadEye: false, Vector2.zero);
            float normalAdsHalfway = grip.AdsAmount;

            grip.BindRig(rig, ballistics.WeaponId, ballistics, weaponHolder.transform);
            grip.TickPose(0.10f, Vector3.zero, true, false, true, false, hasDeadEye: true, Vector2.zero);
            float deadEyeAdsHalfway = grip.AdsAmount;

            Assert.That(normalAdsHalfway, Is.EqualTo(0.50f).Within(0.001f));
            Assert.That(deadEyeAdsHalfway, Is.EqualTo(0.10f / (0.20f * 0.70f)).Within(0.001f));

            // Full ADS sight alignment across 75, 90, 105 deg Base FOV
            for (int f = 0; f < 30; f++)
                grip.TickPose(0.05f, Vector3.zero, true, false, true, false, hasDeadEye: false, Vector2.zero);

            Assert.That(grip.AdsAmount, Is.EqualTo(1f).Within(0.0001f));

            float[] fovs = { 75f, 90f, 105f };
            for (int i = 0; i < fovs.Length; i++)
            {
                camRig.SyncFov(fovs[i], grip.AdsAmount);
                Vector3 vmVp = camRig.ViewModelCamera.WorldToViewportPoint(rig.AdsSightAnchor.position);
                Vector3 baseVp = camRig.BaseCamera.WorldToViewportPoint(rig.AdsSightAnchor.position);

                Assert.That(vmVp.x, Is.EqualTo(0.5f).Within(0.002f), $"VM viewport X misaligned at {fovs[i]} FOV");
                Assert.That(vmVp.y, Is.EqualTo(0.5f).Within(0.002f), $"VM viewport Y misaligned at {fovs[i]} FOV");
                Assert.That(vmVp.z, Is.EqualTo(rig.AdsSightDistance).Within(0.002f), $"VM sight depth misaligned at {fovs[i]} FOV");
                Assert.That(baseVp.x, Is.EqualTo(0.5f).Within(0.002f), $"Base viewport X misaligned at {fovs[i]} FOV");
                Assert.That(baseVp.y, Is.EqualTo(0.5f).Within(0.002f), $"Base viewport Y misaligned at {fovs[i]} FOV");
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator ViewModelCameraRig_ConfiguresLayer29OverlayCamera_IdempotentlyInUrpStack()
        {
            var playerGo = new GameObject("PlayerCamTest");
            _spawned.Add(playerGo);

            var baseCamGo = new GameObject("Main Camera");
            baseCamGo.transform.SetParent(playerGo.transform, false);
            var baseCam = baseCamGo.AddComponent<Camera>();
            baseCam.cullingMask = ~0;

            var rig = playerGo.AddComponent<CoopViewModelCameraRig>();
            rig.Configure(baseCam, 90f);
            rig.Configure(baseCam, 90f); // idempotent second call

            int layerMask = 1 << CoopWeaponViewModelRig.ViewModelLayer;
            Assert.That(rig.IsOverlayConfigured, Is.True);
            Assert.That(baseCam.cullingMask & layerMask, Is.EqualTo(0));
            Assert.That(rig.ViewModelCamera.cullingMask, Is.EqualTo(layerMask));
            Assert.That(rig.ViewModelCamera.nearClipPlane, Is.EqualTo(0.01f).Within(0.0001f));
            Assert.That(rig.ViewModelCamera.farClipPlane, Is.EqualTo(10f).Within(0.0001f));

            UniversalAdditionalCameraData overlayData = rig.ViewModelCamera.GetUniversalAdditionalCameraData();
            UniversalAdditionalCameraData baseData = baseCam.GetUniversalAdditionalCameraData();

            Assert.That(overlayData.renderType, Is.EqualTo(CameraRenderType.Overlay));
            Assert.That(overlayData.renderShadows, Is.False);
            Assert.That(overlayData.renderPostProcessing, Is.False);
            Assert.That(baseData.cameraStack.Count, Is.EqualTo(1));
            Assert.That(baseData.cameraStack[0], Is.EqualTo(rig.ViewModelCamera));

            UnityEngine.Object.DestroyImmediate(rig);
            Assert.That(baseData.cameraStack.Count, Is.EqualTo(0), "Destroying CoopViewModelCameraRig must clean cameraStack.");

            yield return null;
        }

        [UnityTest]
        public IEnumerator FirstPersonWeaponGrip_TickPose_AllocatesZeroBytesAcross60ContinuousFrames()
        {
            var root = new GameObject("ZeroAllocGripTest");
            _spawned.Add(root);

            var camGo = new GameObject("BaseCamera");
            camGo.transform.SetParent(root.transform, false);
            var baseCam = camGo.AddComponent<Camera>();
            var camRig = root.AddComponent<CoopViewModelCameraRig>();
            camRig.Configure(baseCam, 90f);

            var holder = new GameObject("WeaponHolder");
            holder.transform.SetParent(camGo.transform, false);

            var vmGo = new GameObject("VM_ZeroAlloc");
            vmGo.transform.SetParent(holder.transform, false);
            var sight = new GameObject("AdsSightAnchor");
            sight.transform.SetParent(vmGo.transform, false);
            sight.transform.localPosition = new Vector3(0f, 0.06f, -0.04f);

            var vmRig = vmGo.AddComponent<CoopWeaponViewModelRig>();
            vmRig.AdsSightAnchor = sight.transform;
            vmRig.ApplyViewModelLayerRecursive();

            var grip = root.AddComponent<CoopFirstPersonWeaponGrip>();
            var spec = new WeaponBallisticsSpec(new WeaponId("wpn_ar556_carbine"), 2.1f, 0.45f, 1.35f, 0.45f, 8.5f, 95f, 1, 0, 0.19f);
            grip.BindRig(vmRig, spec.WeaponId, spec, holder.transform);

            // Warm up
            for (int i = 0; i < 5; i++)
            {
                grip.TickPose(1f / 60f, new Vector3(4.5f, 0f, 1.2f), true, false, true, false, false, new Vector2(1.5f, -0.8f));
                camRig.SyncFov(90f, grip.AdsAmount);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int frame = 0; frame < 60; frame++)
            {
                grip.TickPose(1f / 60f, new Vector3(4.5f, 0f, 1.2f), true, false, true, false, false, new Vector2(1.5f, -0.8f));
                camRig.SyncFov(90f, grip.AdsAmount);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L), "CoopFirstPersonWeaponGrip.TickPose + SyncFov must allocate 0 B/frame.");

            yield return null;
        }

        [UnityTest]
        public IEnumerator FirstPersonWeaponGrip_ProceduralMotion_RespondsToBobJumpSprintRecoilAndEquipDraw()
        {
            var root = new GameObject("ProceduralMotionTest");
            _spawned.Add(root);

            var holder = new GameObject("WeaponHolder");
            holder.transform.SetParent(root.transform, false);

            var vmGo = new GameObject("VM_Proc");
            vmGo.transform.SetParent(holder.transform, false);
            var rig = vmGo.AddComponent<CoopWeaponViewModelRig>();
            rig.HipPositionOffset = new Vector3(0.20f, -0.18f, 0.42f);
            rig.HipRotationEuler = Vector3.zero;

            var grip = root.AddComponent<CoopFirstPersonWeaponGrip>();
            var spec = new WeaponBallisticsSpec(new WeaponId("wpn_357_revolver"), 1.8f, 0.2f, 3.1f, 0.7f, 7.5f, 90f, 1, 0, 0.17f);
            grip.BindRig(rig, spec.WeaponId, spec, holder.transform);

            // Walk bob
            for (int i = 0; i < 12; i++)
                grip.TickPose(0.02f, new Vector3(5.4f, 0f, 0f), true, false, false, false, false, Vector2.zero);
            Assert.That(Vector3.Distance(holder.transform.localPosition, rig.HipPositionOffset), Is.GreaterThan(0.002f),
                "Grounded walking velocity must induce weapon bob / banking.");

            // Jump & landing dip
            grip.BindRig(rig, spec.WeaponId, spec, holder.transform);
            grip.TickPose(0.016f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            grip.TickPose(0.016f, Vector3.zero, false, false, false, false, false, Vector2.zero);
            grip.TickPose(0.016f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            grip.TickPose(0.032f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            Assert.That(holder.transform.localPosition.y, Is.LessThan(rig.HipPositionOffset.y - 0.002f),
                "Landing transition must produce downward dip.");

            // Sprint tilt
            grip.BindRig(rig, spec.WeaponId, spec, holder.transform);
            for (int i = 0; i < 12; i++)
                grip.TickPose(0.05f, new Vector3(0f, 0f, 7.8f), true, true, false, false, false, Vector2.zero);
            Assert.That(Quaternion.Angle(holder.transform.localRotation, Quaternion.identity), Is.GreaterThan(10f),
                "Sprinting must tilt weapon into tactical carry.");

            // Recoil kick & recovery
            grip.BindRig(rig, spec.WeaponId, spec, holder.transform);
            grip.NotifyShotFired(3.1f, 0.7f);
            grip.TickPose(0.016f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            Assert.That(holder.transform.localPosition.z, Is.LessThan(rig.HipPositionOffset.z - 0.01f),
                "Shot fired must kick weapon rearward.");
            for (int i = 0; i < 60; i++)
                grip.TickPose(0.02f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            Assert.That(holder.transform.localPosition.z, Is.EqualTo(rig.HipPositionOffset.z).Within(0.003f),
                "Recoil must recover cleanly to hip rest.");

            // Equip draw-up
            grip.NotifyWeaponEquipped();
            grip.TickPose(0.016f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            Assert.That(holder.transform.localPosition.y, Is.LessThan(rig.HipPositionOffset.y - 0.05f),
                "Equipping weapon must start from lowered draw offset.");
            for (int i = 0; i < 40; i++)
                grip.TickPose(0.02f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            Assert.That(holder.transform.localPosition.y, Is.EqualTo(rig.HipPositionOffset.y).Within(0.003f),
                "Equip draw must settle cleanly at hip rest.");

            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerController_BindsSharedLoadoutToWeaponRuntimeAdapter_AndEnforcesLayer29()
        {
            var matchGo = new GameObject("TestMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("TestPlayer");
            _spawned.Add(playerGo);
            playerGo.AddComponent<CharacterController>();
            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(playerGo.transform, false);
            var cam = camGo.AddComponent<Camera>();
            var holderGo = new GameObject("WeaponHolder");
            holderGo.transform.SetParent(camGo.transform, false);

            var vmCamRig = playerGo.AddComponent<CoopViewModelCameraRig>();
            var grip = playerGo.AddComponent<CoopFirstPersonWeaponGrip>();
            var adapter = playerGo.AddComponent<WeaponRuntimeAdapter>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, holderGo.transform);
            player.ConfigureViewModelRig(grip, vmCamRig);
            match.ConfigureSceneReferences(null, null, null, player);

            yield return null;

            Assert.That(player.CurrentViewModel, Is.Not.Null);
            Assert.That(player.CurrentViewModel.layer, Is.EqualTo(CoopWeaponViewModelRig.ViewModelLayer));
            Assert.That(vmCamRig.IsOverlayConfigured, Is.True);

            Renderer[] renderers = player.CurrentViewModel.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Assert.That(renderers[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(renderers[i].receiveShadows, Is.False);
            }

            int ammoBefore = player.Loadout.ActiveSlot.AmmoInMag;
            bool fired = adapter.TryFire(1u, cam.transform.position, cam.transform.forward, out _);
            Assert.That(fired, Is.True);
            Assert.That(player.Loadout.ActiveSlot.AmmoInMag, Is.EqualTo(ammoBefore - 1),
                "CoopPlayerController and WeaponRuntimeAdapter must share a single CoopWeaponLoadout instance.");
        }

        [UnityTest]
        public IEnumerator AllSevenGeneratedFirearmPrefabs_AlignRealAdsSightAnchorAcross75To105Fov_AndHaveForwardMuzzles()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null, "CoopPolygonThemeCatalog.asset must exist.");
            BalanceCatalog balance = BalanceCatalog.CreateDefaultV2();

            var root = new GameObject("RealPrefabAdsSuite");
            _spawned.Add(root);

            var camGo = new GameObject("BaseCamera");
            camGo.transform.SetParent(root.transform, false);
            var baseCam = camGo.AddComponent<Camera>();
            var camRig = root.AddComponent<CoopViewModelCameraRig>();
            camRig.Configure(baseCam, 90f);

            var holder = new GameObject("WeaponHolder");
            holder.transform.SetParent(camGo.transform, false);
            var grip = root.AddComponent<CoopFirstPersonWeaponGrip>();

            string[] firearmIds =
            {
                "wpn_m9_9mm",
                "wpn_357_revolver",
                "wpn_compact_45",
                "wpn_m870_pump",
                "wpn_ar556_carbine",
                "wpn_mk14_scout",
                "wpn_arc_disruptor"
            };

            float m9Zoom = 0f;
            float mk14Zoom = 0f;
            float[] fovs = { 75f, 90f, 105f };

            for (int w = 0; w < firearmIds.Length; w++)
            {
                WeaponId id = new WeaponId(firearmIds[w]);
                GameObject prefab = catalog.GetWeaponViewModel(id);
                Assert.That(prefab, Is.Not.Null, $"Missing generated prefab for {id.Value}");

                GameObject vm = UnityEngine.Object.Instantiate(prefab, holder.transform, false);
                var rig = vm.GetComponent<CoopWeaponViewModelRig>();
                Assert.That(rig, Is.Not.Null);
                Assert.That(rig.MuzzleSocket.localPosition.z, Is.GreaterThan(rig.AdsSightAnchor.localPosition.z),
                    $"{id.Value} MuzzleSocket must be ahead of AdsSightAnchor.");
                Assert.That(rig.AdsZoomMultiplier, Is.InRange(0.60f, 0.90f),
                    $"{id.Value} AdsZoomMultiplier out of calibrated range.");

                if (id.Value == "wpn_m9_9mm") m9Zoom = rig.AdsZoomMultiplier;
                if (id.Value == "wpn_mk14_scout") mk14Zoom = rig.AdsZoomMultiplier;

                grip.BindRig(rig, id, balance.GetBallistics(id), holder.transform);
                for (int f = 0; f < 30; f++)
                    grip.TickPose(0.05f, Vector3.zero, true, false, true, false, false, Vector2.zero);

                Assert.That(grip.AdsAmount, Is.EqualTo(1f).Within(0.0001f));

                for (int i = 0; i < fovs.Length; i++)
                {
                    camRig.SyncFov(fovs[i], grip.AdsAmount, rig.AdsZoomMultiplier);
                    Vector3 vmVp = camRig.ViewModelCamera.WorldToViewportPoint(rig.AdsSightAnchor.position);
                    Vector3 baseVp = camRig.BaseCamera.WorldToViewportPoint(rig.AdsSightAnchor.position);

                    Assert.That(vmVp.x, Is.EqualTo(0.5f).Within(0.002f), $"{id.Value} VM viewport X at {fovs[i]}");
                    Assert.That(vmVp.y, Is.EqualTo(0.5f).Within(0.002f), $"{id.Value} VM viewport Y at {fovs[i]}");
                    Assert.That(baseVp.x, Is.EqualTo(0.5f).Within(0.002f), $"{id.Value} Base viewport X at {fovs[i]}");
                    Assert.That(baseVp.y, Is.EqualTo(0.5f).Within(0.002f), $"{id.Value} Base viewport Y at {fovs[i]}");
                }

                UnityEngine.Object.DestroyImmediate(vm);
            }

            Assert.That(mk14Zoom, Is.LessThan(m9Zoom), "MK14 Scout DMR must zoom tighter than M9 pistol.");
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator FirstPersonWeaponGrip_ArticulatesAllFiveMechanicalReloadStages_AndShellByShell_WithZeroAlloc()
        {
            var root = new GameObject("ReloadStagesTest");
            _spawned.Add(root);

            var holder = new GameObject("WeaponHolder");
            holder.transform.SetParent(root.transform, false);

            var vmGo = new GameObject("VM_Reload");
            vmGo.transform.SetParent(holder.transform, false);
            var rig = vmGo.AddComponent<CoopWeaponViewModelRig>();
            rig.HipPositionOffset = new Vector3(0.21f, -0.18f, 0.43f);

            var grip = root.AddComponent<CoopFirstPersonWeaponGrip>();
            var spec = new WeaponBallisticsSpec(new WeaponId("wpn_ar556_carbine"), 2.1f, 0.45f, 1.35f, 0.45f, 8.5f, 95f, 1, 0, 0.19f);
            grip.BindRig(rig, spec.WeaponId, spec, holder.transform);

            for (int i = 0; i < 15; i++)
                grip.TickPose(0.02f, Vector3.zero, true, false, false, true, false, Vector2.zero,
                    MechanicalReloadStage.ReserveLocked, 0.5f, false);
            Vector3 reserveLockedPos = grip.CurrentLocalPosition;

            for (int i = 0; i < 20; i++)
                grip.TickPose(0.02f, Vector3.zero, true, false, false, true, false, Vector2.zero,
                    MechanicalReloadStage.MagOut, 0.5f, false);
            Vector3 magOutPos = grip.CurrentLocalPosition;

            for (int i = 0; i < 20; i++)
                grip.TickPose(0.02f, Vector3.zero, true, false, false, true, false, Vector2.zero,
                    MechanicalReloadStage.MagIn, 0.5f, false);
            Vector3 magInPos = grip.CurrentLocalPosition;

            for (int i = 0; i < 20; i++)
                grip.TickPose(0.02f, Vector3.zero, true, false, false, true, false, Vector2.zero,
                    MechanicalReloadStage.Chambered, 0.5f, false);
            Vector3 chamberedPos = grip.CurrentLocalPosition;

            Assert.That(magOutPos.y, Is.LessThan(chamberedPos.y - 0.02f),
                "MagOut stage must dip weapon noticeably lower than Chambered stage.");
            Assert.That(chamberedPos.z, Is.LessThan(reserveLockedPos.z - 0.015f),
                "Chambered bolt/slide rack pulse must pull rearward on Z.");
            Assert.That(magInPos.y, Is.GreaterThan(magOutPos.y + 0.02f),
                "MagIn seating pulse must lift weapon compared to MagOut drop.");

            // M870 shell-by-shell cant check + 60-frame 0 B GC check
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                float prog = (f % 20) / 20f;
                grip.TickPose(1f / 60f, Vector3.zero, true, false, false, true, false, Vector2.zero,
                    MechanicalReloadStage.MagIn, prog, isShellByShell: true);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L), "5-stage reload articulation must allocate 0 B/frame.");
            Assert.That(Quaternion.Angle(holder.transform.localRotation, Quaternion.identity), Is.GreaterThan(18f),
                "Shell-by-shell reload must roll shotgun to expose loading port.");

            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerController_ScalesAdsMouseSensitivity_ClampsBaseFov75To105_AndAppliesOverclockMpbWithoutMaterialLeak()
        {
            var matchGo = new GameObject("TestMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("TestPlayer");
            _spawned.Add(playerGo);
            playerGo.AddComponent<CharacterController>();
            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(playerGo.transform, false);
            var cam = camGo.AddComponent<Camera>();
            var holderGo = new GameObject("WeaponHolder");
            holderGo.transform.SetParent(camGo.transform, false);

            var vmCamRig = playerGo.AddComponent<CoopViewModelCameraRig>();
            var grip = playerGo.AddComponent<CoopFirstPersonWeaponGrip>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, holderGo.transform);
            player.ConfigureViewModelRig(grip, vmCamRig);
            match.ConfigureSceneReferences(null, null, null, player);

            yield return null;

            player.SetBaseFovDegrees(50f);
            Assert.That(player.BaseFovDegrees, Is.EqualTo(75f).Within(0.001f));
            player.SetBaseFovDegrees(130f);
            Assert.That(player.BaseFovDegrees, Is.EqualTo(105f).Within(0.001f));

            float hipSens = player.GetEffectiveMouseSensitivity();
            for (int i = 0; i < 20; i++)
                grip.TickPose(0.05f, Vector3.zero, true, false, true, false, false, Vector2.zero);
            Assert.That(grip.AdsAmount, Is.EqualTo(1f).Within(0.001f));

            float adsSens = player.GetEffectiveMouseSensitivity();
            Assert.That(adsSens, Is.LessThan(hipSens * 0.75f),
                "ADS mouse sensitivity must scale down noticeably compared to hipfire.");

            CoopWeaponViewModelRig vmRig = player.ActiveViewModelRig;
            Assert.That(vmRig, Is.Not.Null);
            Renderer firstRenderer = vmRig.GetComponentInChildren<Renderer>(true);
            Assert.That(firstRenderer, Is.Not.Null);
            Material originalSharedMat = firstRenderer.sharedMaterial;

            vmRig.ApplyOverclockVisual(OverclockTier.Tier2, isWonderWeapon: false);
            Assert.That(firstRenderer.HasPropertyBlock(), Is.True,
                "Overclock Tier2 must apply visual tint via MaterialPropertyBlock.");
            Assert.That(firstRenderer.sharedMaterial, Is.SameAs(originalSharedMat),
                "MaterialPropertyBlock must not mutate or instance sharedMaterial.");

            vmRig.ApplyOverclockVisual(OverclockTier.Tier0, isWonderWeapon: false);
            Assert.That(firstRenderer.HasPropertyBlock(), Is.False,
                "Tier0 non-wonder weapon must clear MaterialPropertyBlock.");
        }

        [UnityTest]
        public IEnumerator ViewModelCameraRig_ConfiguresIsolatedLayer29FillLight_WithZeroShadows()
        {
            var playerGo = new GameObject("FillLightCamTest");
            _spawned.Add(playerGo);

            var baseCamGo = new GameObject("Main Camera");
            baseCamGo.transform.SetParent(playerGo.transform, false);
            var baseCam = baseCamGo.AddComponent<Camera>();

            var rig = playerGo.AddComponent<CoopViewModelCameraRig>();
            rig.Configure(baseCam, 90f);
            rig.Configure(baseCam, 90f); // idempotent check

            Assert.That(rig.ViewModelFillLight, Is.Not.Null);
            Assert.That(rig.ViewModelFillLight.cullingMask, Is.EqualTo(1 << CoopWeaponViewModelRig.ViewModelLayer));
            Assert.That(rig.ViewModelFillLight.shadows, Is.EqualTo(LightShadows.None));
            Assert.That(rig.ViewModelCamera.GetComponentsInChildren<Light>(true).Length, Is.EqualTo(1),
                "Idempotent Configure() must not duplicate ViewModelFillLight.");

            yield return null;
        }
    }
}
