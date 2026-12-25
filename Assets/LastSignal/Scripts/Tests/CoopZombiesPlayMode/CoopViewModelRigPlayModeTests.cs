using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopViewModelRigPlayModeTests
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
        public IEnumerator ViewModelRig_AttachesAndSwitchesWeapons_AcrossSlot1AndSlot2_WithoutExceptions()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null, "CoopPolygonThemeCatalog.asset must exist.");
            Assert.That(catalog.FirstPersonArmsPrefab, Is.Not.Null, "FirstPersonArmsPrefab must be registered in catalog.");

            GameObject armsGo = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab);
            _spawned.Add(armsGo);
            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            Assert.That(armsRig, Is.Not.Null, "PF_1P_WradArms_Rig must have CoopFirstPersonViewModelRig.");

            GameObject slot1Prefab = catalog.GetWeaponViewModel(new WeaponId("wpn_m9_9mm"));
            GameObject slot2Prefab = catalog.GetWeaponViewModel(new WeaponId("wpn_ar556_carbine"));
            Assert.That(slot1Prefab, Is.Not.Null);
            Assert.That(slot2Prefab, Is.Not.Null);

            GameObject slot1Go = UnityEngine.Object.Instantiate(slot1Prefab);
            slot1Go.transform.position = new Vector3(0.18f, -0.15f, 0.40f);
            _spawned.Add(slot1Go);
            var slot1Sockets = slot1Go.GetComponent<WeaponSocketAuthoring>();
            Assert.That(slot1Sockets, Is.Not.Null, "M9 Tact-9mm must have WeaponSocketAuthoring.");

            GameObject slot2Go = UnityEngine.Object.Instantiate(slot2Prefab);
            slot2Go.transform.position = new Vector3(0.22f, -0.18f, 0.48f);
            _spawned.Add(slot2Go);
            var slot2Sockets = slot2Go.GetComponent<WeaponSocketAuthoring>();
            Assert.That(slot2Sockets, Is.Not.Null, "AR-556 Carbine must have WeaponSocketAuthoring.");

            yield return null;

            armsRig.AttachWeapon(slot1Sockets);
            Assert.That(armsRig.IsWeaponAttached, Is.True);
            Assert.That(armsRig.AttachedSockets, Is.SameAs(slot1Sockets));
            Assert.That(armsRig.IkRig.weight, Is.EqualTo(1f).Within(0.001f));
            Assert.That(armsRig.RightArmIk.weight, Is.EqualTo(1f).Within(0.001f));
            Assert.That(armsRig.LeftArmIk.weight, Is.EqualTo(1f).Within(0.001f));
            Assert.That(Vector3.Distance(armsRig.RightHandTarget.position, slot1Sockets.RightHandGrip.position), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(armsRig.LeftHandTarget.position, slot1Sockets.LeftHandGrip.position), Is.LessThan(0.001f));

            armsRig.AttachWeapon(slot2Sockets);
            Assert.That(armsRig.AttachedSockets, Is.SameAs(slot2Sockets));
            Assert.That(Vector3.Distance(armsRig.RightHandTarget.position, slot2Sockets.RightHandGrip.position), Is.LessThan(0.001f));
            Assert.That(Vector3.Distance(armsRig.LeftHandTarget.position, slot2Sockets.LeftHandGrip.position), Is.LessThan(0.001f));

            armsRig.DetachWeapon();
            Assert.That(armsRig.IsWeaponAttached, Is.False);
            Assert.That(armsRig.IkRig.weight, Is.EqualTo(0f).Within(0.001f));
            Assert.That(armsRig.RightArmIk.weight, Is.EqualTo(0f).Within(0.001f));
            Assert.That(armsRig.LeftArmIk.weight, Is.EqualTo(0f).Within(0.001f));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ViewModelRig_SteadyStateLateUpdate_AllocatesZeroBytes()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.FirstPersonArmsPrefab, Is.Not.Null);

            GameObject armsGo = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab);
            _spawned.Add(armsGo);
            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();

            GameObject weaponGo = UnityEngine.Object.Instantiate(catalog.GetWeaponViewModel(new WeaponId("wpn_m9_9mm")));
            weaponGo.transform.position = new Vector3(0.19f, -0.17f, 0.40f);
            _spawned.Add(weaponGo);
            var sockets = weaponGo.GetComponent<WeaponSocketAuthoring>();

            armsRig.AttachWeapon(sockets);
            yield return null;

            // Warmup JIT & caches
            for (int i = 0; i < 10; i++)
            {
                weaponGo.transform.localPosition = new Vector3(0.19f + i * 0.001f, -0.17f, 0.40f);
                armsRig.SyncIkTargetsImmediate();
            }

            long beforeThreadBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                weaponGo.transform.localPosition = new Vector3(0.19f + (f % 5) * 0.002f, -0.17f, 0.40f);
                armsRig.SyncIkTargetsImmediate();
            }
            long afterThreadBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterThreadBytes - beforeThreadBytes, Is.EqualTo(0L),
                "CoopFirstPersonViewModelRig steady-state IK sync must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ViewModelCameraSetup_StacksOverlayCameraOnMainCamera_AndCullsOnlyViewModelLayer()
        {
            Assert.That(LayerMask.NameToLayer(CoopViewModelCameraSetup.ViewModelLayerName),
                Is.EqualTo(CoopWeaponViewModelRig.ViewModelLayer),
                "TagManager Layer 29 must be named 'ViewModel'.");

            var playerGo = new GameObject("OverlaySetupTestPlayer");
            _spawned.Add(playerGo);

            var mainCamGo = new GameObject("Main Camera");
            mainCamGo.transform.SetParent(playerGo.transform, false);
            var mainCam = mainCamGo.AddComponent<Camera>();
            mainCam.cullingMask = ~0;

            var setup = playerGo.AddComponent<CoopViewModelCameraSetup>();
            bool configured = setup.Configure(mainCam, 90f);

            Assert.That(configured, Is.True);
            Assert.That(setup.IsOverlayConfigured, Is.True);

            int vmLayer = CoopViewModelCameraSetup.ResolveViewModelLayer();
            int vmMask = 1 << vmLayer;
            Assert.That(vmLayer, Is.EqualTo(29));
            Assert.That(mainCam.cullingMask & vmMask, Is.EqualTo(0), "Main Camera must exclude ViewModel layer.");
            Assert.That(setup.ViewModelCamera.cullingMask, Is.EqualTo(vmMask), "Overlay Camera must cull ONLY ViewModel layer.");
            Assert.That(setup.ViewModelCamera.clearFlags, Is.EqualTo(CameraClearFlags.Depth));
            Assert.That(setup.ViewModelCamera.nearClipPlane, Is.EqualTo(0.01f).Within(0.0001f));
            Assert.That(setup.ViewModelCamera.fieldOfView, Is.InRange(58f, 65f));

            UniversalAdditionalCameraData overlayData = setup.ViewModelCamera.GetUniversalAdditionalCameraData();
            UniversalAdditionalCameraData baseData = mainCam.GetUniversalAdditionalCameraData();
            Assert.That(overlayData.renderType, Is.EqualTo(CameraRenderType.Overlay));
            Assert.That(baseData.cameraStack, Contains.Item(setup.ViewModelCamera));

            setup.SetOverlayActive(false);
            Assert.That(setup.ViewModelCamera.enabled, Is.False);
            setup.SetOverlayActive(true);
            Assert.That(setup.ViewModelCamera.enabled, Is.True);

            yield return null;
        }

        [UnityTest]
        public IEnumerator ViewModelRig_SetVisibleFalse_DisablesRenderersAndIkWeight_WithZeroAlloc()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            GameObject armsGo = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab);
            _spawned.Add(armsGo);
            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            GameObject weaponGo = UnityEngine.Object.Instantiate(catalog.GetWeaponViewModel(new WeaponId("wpn_m9_9mm")));
            _spawned.Add(weaponGo);

            armsRig.AttachWeapon(weaponGo.GetComponent<WeaponSocketAuthoring>());
            yield return null;

            Renderer[] renderers = armsGo.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.GreaterThan(0));

            // Warmup
            armsRig.SetVisible(false);
            armsRig.SetVisible(true);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            armsRig.SetVisible(false);
            long afterHideBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterHideBytes - beforeBytes, Is.EqualTo(0L), "SetVisible(false) must allocate 0 B.");
            Assert.That(armsRig.IsVisible, Is.False);
            Assert.That(armsRig.IkRig.weight, Is.EqualTo(0f).Within(0.001f));
            for (int i = 0; i < renderers.Length; i++)
                Assert.That(renderers[i].enabled, Is.False, "All 1P arm renderers must be disabled when SetVisible(false).");

            armsRig.SetVisible(true);
            Assert.That(armsRig.IsVisible, Is.True);
            Assert.That(armsRig.IkRig.weight, Is.EqualTo(1f).Within(0.001f));
            for (int i = 0; i < renderers.Length; i++)
                Assert.That(renderers[i].enabled, Is.True);
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator CatalogAssets_WradArmsPrefabAndAllWeaponSockets_MeetUrpLayer29AndRiggingContracts()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.FirstPersonArmsPrefab, Is.Not.Null, "FirstPersonArmsPrefab must be set.");

            GameObject armsGo = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab);
            _spawned.Add(armsGo);

            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            Assert.That(armsRig, Is.Not.Null);
            Assert.That(armsGo.GetComponent<Animator>(), Is.Not.Null);
            Assert.That(armsRig.RigBuilder, Is.Not.Null);
            Assert.That(armsRig.IkRig, Is.Not.Null);
            Assert.That(armsRig.RightArmIk, Is.Not.Null);
            Assert.That(armsRig.LeftArmIk, Is.Not.Null);
            Assert.That(armsRig.RightArmIk.data.root.name, Is.EqualTo("bicep.r"));
            Assert.That(armsRig.RightArmIk.data.mid.name, Is.EqualTo("forearm.r"));
            Assert.That(armsRig.RightArmIk.data.tip.name, Is.EqualTo("wrist.r"));
            Assert.That(armsRig.LeftArmIk.data.root.name, Is.EqualTo("bicep.l"));
            Assert.That(armsRig.LeftArmIk.data.mid.name, Is.EqualTo("forearm.l"));
            Assert.That(armsRig.LeftArmIk.data.tip.name, Is.EqualTo("wrist.l"));

            Transform[] armsTransforms = armsGo.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < armsTransforms.Length; i++)
                Assert.That(armsTransforms[i].gameObject.layer, Is.EqualTo(29), $"Arm child {armsTransforms[i].name} must be on Layer 29.");

            Renderer[] armsRenderers = armsGo.GetComponentsInChildren<Renderer>(true);
            Assert.That(armsRenderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < armsRenderers.Length; i++)
            {
                Assert.That(armsRenderers[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(armsRenderers[i].receiveShadows, Is.False);
                Material mat = armsRenderers[i].sharedMaterial;
                Assert.That(mat, Is.Not.Null);
                Assert.That(mat.shader, Is.Not.Null);
                Assert.That(mat.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            }

            string[] allWeaponIds =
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

            for (int i = 0; i < allWeaponIds.Length; i++)
            {
                GameObject weaponPrefab = catalog.GetWeaponViewModel(new WeaponId(allWeaponIds[i]));
                Assert.That(weaponPrefab, Is.Not.Null, $"Missing prefab for {allWeaponIds[i]}");
                GameObject weaponGo = UnityEngine.Object.Instantiate(weaponPrefab);
                _spawned.Add(weaponGo);

                var sockets = weaponGo.GetComponent<WeaponSocketAuthoring>();
                Assert.That(sockets, Is.Not.Null, $"Missing WeaponSocketAuthoring on {allWeaponIds[i]}");
                Assert.That(sockets.RightHandGrip, Is.Not.Null, $"Missing RightHandGrip on {allWeaponIds[i]}");
                Assert.That(sockets.LeftHandGrip, Is.Not.Null, $"Missing LeftHandGrip on {allWeaponIds[i]}");
                Assert.That(sockets.MagazinePivot, Is.Not.Null, $"Missing MagazinePivot on {allWeaponIds[i]}");
                Assert.That(sockets.Muzzle, Is.Not.Null, $"Missing Muzzle on {allWeaponIds[i]}");
                Assert.That(sockets.AdsPivot, Is.Not.Null, $"Missing AdsPivot on {allWeaponIds[i]}");
                Assert.That(sockets.RightHandGrip.gameObject.layer, Is.EqualTo(29));
                Assert.That(sockets.LeftHandGrip.gameObject.layer, Is.EqualTo(29));
            }
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayerController_Slot1ToSlot2Switch_RebindsFirstPersonViewModelRig()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            var matchGo = new GameObject("SChar01TestMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("SChar01TestPlayer");
            _spawned.Add(playerGo);
            playerGo.AddComponent<CharacterController>();
            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(playerGo.transform, false);
            var cam = camGo.AddComponent<Camera>();
            var holderGo = new GameObject("WeaponHolder");
            holderGo.transform.SetParent(camGo.transform, false);

            var vmCamRig = playerGo.AddComponent<CoopViewModelCameraRig>();
            var vmCamSetup = playerGo.AddComponent<CoopViewModelCameraSetup>();
            var grip = playerGo.AddComponent<CoopFirstPersonWeaponGrip>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, holderGo.transform);
            player.ConfigureViewModelRig(grip, vmCamRig);
            match.ConfigureSceneReferences(catalog, null, null, player);

            yield return null;

            Assert.That(player.FirstPersonArmsRig, Is.Not.Null, "CoopPlayerController must spawn 1P arms via ThemeCatalog.");
            Assert.That(player.ActiveWeaponSockets, Is.Not.Null);
            Assert.That(player.FirstPersonArmsRig.AttachedSockets, Is.SameAs(player.ActiveWeaponSockets));
            Assert.That(vmCamSetup.IsOverlayConfigured, Is.True);

            WeaponSocketAuthoring slot1Sockets = player.ActiveWeaponSockets;
            BalanceCatalog balance = BalanceCatalog.CreateDefaultV2();
            Assert.That(balance.Weapons.TryGetValue(new WeaponId("wpn_ar556_carbine"), out WeaponSpec carbineSpec), Is.True);
            bool wasAmmoRefill = player.Loadout.EquipOrBuyWeapon(carbineSpec, out int slot2Index);
            Assert.That(wasAmmoRefill, Is.False);
            Assert.That(slot2Index, Is.EqualTo(1));
            player.OnWeaponAcquiredFromStation();

            WeaponSocketAuthoring slot2Sockets = player.ActiveWeaponSockets;
            Assert.That(slot2Sockets, Is.Not.Null);
            Assert.That(slot2Sockets, Is.Not.SameAs(slot1Sockets));
            Assert.That(player.FirstPersonArmsRig.AttachedSockets, Is.SameAs(slot2Sockets));
            Assert.That(player.CurrentViewModel.layer, Is.EqualTo(29));

            // Switch from Slot 2 -> Slot 1
            yield return new WaitForSeconds(0.6f);
            float waitStart1 = Time.realtimeSinceStartup;
            while (!player.CanSwapWeapon && Time.realtimeSinceStartup - waitStart1 < 3f)
                yield return null;
            Assert.That(player.TrySwitchSlot(0), Is.True, "TrySwitchSlot(0) must switch from Slot 2 to Slot 1.");

            WeaponSocketAuthoring reboundSlot1Sockets = player.ActiveWeaponSockets;
            Assert.That(reboundSlot1Sockets, Is.Not.Null);
            Assert.That(reboundSlot1Sockets, Is.Not.SameAs(slot2Sockets));
            Assert.That(player.FirstPersonArmsRig.AttachedSockets, Is.SameAs(reboundSlot1Sockets));
            Assert.That(player.CurrentViewModel.layer, Is.EqualTo(29));

            // Switch back from Slot 1 -> Slot 2
            yield return new WaitForSeconds(0.6f);
            float waitStart2 = Time.realtimeSinceStartup;
            while (!player.CanSwapWeapon && Time.realtimeSinceStartup - waitStart2 < 3f)
                yield return null;
            Assert.That(player.TrySwitchSlot(1), Is.True, "TrySwitchSlot(1) must switch back from Slot 1 to Slot 2.");
            Assert.That(player.ActiveWeaponSockets, Is.Not.Null);
            Assert.That(player.ActiveWeaponSockets, Is.Not.SameAs(reboundSlot1Sockets));
            Assert.That(player.FirstPersonArmsRig.AttachedSockets, Is.SameAs(player.ActiveWeaponSockets));
            Assert.That(player.CurrentViewModel.layer, Is.EqualTo(29));

            // Remote player visibility guard check
            player.SetLocalViewModelVisibility(false);
            Assert.That(player.IsLocalViewModelVisible, Is.False);
            Assert.That(player.FirstPersonArmsRig.IsVisible, Is.False);
            Assert.That(vmCamSetup.ViewModelCamera.enabled, Is.False);
            Assert.That(holderGo.activeSelf, Is.False);
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ViewModelRig_FingerPoses_WireAll30Bones_ApplyPerArchetype_AndAllocateZeroBytes()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            GameObject armsGo = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab);
            _spawned.Add(armsGo);
            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            Assert.That(armsRig, Is.Not.Null);

            GameObject pistolGo = UnityEngine.Object.Instantiate(catalog.GetWeaponViewModel(new WeaponId("wpn_m9_9mm")));
            _spawned.Add(pistolGo);
            var pistolSockets = pistolGo.GetComponent<WeaponSocketAuthoring>();

            GameObject rifleGo = UnityEngine.Object.Instantiate(catalog.GetWeaponViewModel(new WeaponId("wpn_ar556_carbine")));
            _spawned.Add(rifleGo);
            var rifleSockets = rifleGo.GetComponent<WeaponSocketAuthoring>();

            Transform leftThumb1 = armsGo.transform.Find("armature") != null
                ? FindDeepChild(armsGo.transform, "finger_thumb1.l")
                : FindDeepChild(armsGo.transform, "finger_thumb1.l");
            Assert.That(leftThumb1, Is.Not.Null);
            Quaternion bindThumbRot = leftThumb1.localRotation;

            yield return null;

            Assert.That(armsRig.CachedFingerBoneCount, Is.EqualTo(30),
                "PF_1P_WradArms_Rig must cache all 30 finger bones (15 per hand).");

            armsRig.AttachWeapon(pistolSockets);
            Assert.That(armsRig.ActiveGripPoseType, Is.EqualTo(WeaponGripPoseType.PistolTwoHanded));
            Quaternion pistolThumbRot = leftThumb1.localRotation;
            Assert.That(Quaternion.Angle(bindThumbRot, pistolThumbRot), Is.GreaterThan(2f),
                "PistolTwoHanded pose must rotate left thumb away from bind pose.");

            armsRig.AttachWeapon(rifleSockets);
            Assert.That(armsRig.ActiveGripPoseType, Is.EqualTo(WeaponGripPoseType.RifleCClamp));
            Quaternion rifleThumbRot = leftThumb1.localRotation;
            Assert.That(Quaternion.Angle(pistolThumbRot, rifleThumbRot), Is.GreaterThan(5f),
                "RifleCClamp left thumb pose must differ noticeably from PistolTwoHanded.");

            // Warmup steady-state IK + finger pose calls before measuring GC allocations
            for (int w = 0; w < 8; w++)
            {
                armsRig.SyncIkTargetsImmediate();
                armsRig.ApplyFingerPoseImmediate();
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                armsRig.SyncIkTargetsImmediate();
                armsRig.ApplyFingerPoseImmediate();
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Steady-state SyncIkTargetsImmediate + ApplyFingerPoseImmediate must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

        private static Transform FindDeepChild(Transform parent, string exactName)
        {
            if (parent.name == exactName)
                return parent;
            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform found = FindDeepChild(parent.GetChild(i), exactName);
                if (found != null)
                    return found;
            }
            return null;
        }
    }
}
