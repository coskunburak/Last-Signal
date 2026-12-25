using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif
#if LS_HAS_NGO
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    /// <summary>
    /// S035 Bucket B &amp; Bucket C Verification Suite (WP-01 through WP-06):
    /// Verifies 4-player NGO tactical ping broadcast, host-side rate limiting (<= 3 / 4s),
    /// context-smart raycast classification &amp; mouse-look preservation on wheel release,
    /// pooled 16-marker screen-edge clamping &amp; 8.0s expiration, Tier-2 audio + directional subtitles,
    /// and 0 B/frame steady-state GC projection.
    /// </summary>
    [TestFixture]
    public sealed class CoopPingWheelMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;

            Scene isolated = SceneManager.CreateScene($"S035_PingWheel_{++_sceneSeq}");
            SceneManager.SetActiveScene(isolated);

            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene candidate = SceneManager.GetSceneAt(i);
                if (candidate.IsValid() &&
                    candidate != isolated &&
                    candidate.isLoaded &&
                    !candidate.name.StartsWith("InitTestScene", StringComparison.Ordinal))
                {
                    AsyncOperation unload = SceneManager.UnloadSceneAsync(candidate);
                    for (int f = 0; f < 30 && unload != null && !unload.isDone; f++)
                        yield return null;
                }
            }

            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDownAsync()
        {
            for (int i = _extraObjects.Count - 1; i >= 0; i--)
            {
                if (_extraObjects[i] != null)
                    UnityEngine.Object.Destroy(_extraObjects[i]);
            }
            _extraObjects.Clear();

            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null && boot.SessionState != CoopNetworkSessionState.HostRunning)
                    boot.ShutdownSession();
            }

            yield return null;

            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null)
                    boot.ShutdownSession();
            }

#if LS_HAS_NGO
            for (int frame = 0; frame < 20; frame++)
            {
                bool anyBusy = false;
                for (int i = 0; i < _bootstraps.Count; i++)
                {
                    CoopNetworkBootstrap boot = _bootstraps[i];
                    if (boot != null && boot.NetworkManager != null &&
                        (boot.NetworkManager.IsListening || boot.NetworkManager.ShutdownInProgress))
                    {
                        anyBusy = true;
                        break;
                    }
                }

                if (!anyBusy)
                    break;
                yield return null;
            }
#else
            yield return null;
#endif

            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null && boot.gameObject != null)
                    UnityEngine.Object.Destroy(boot.gameObject);
            }
            _bootstraps.Clear();

            CoopNetworkBootstrap[] leftoverBootstraps = UnityEngine.Object.FindObjectsByType<CoopNetworkBootstrap>();
            for (int i = 0; i < leftoverBootstraps.Length; i++)
            {
                if (leftoverBootstraps[i] != null)
                    UnityEngine.Object.Destroy(leftoverBootstraps[i].gameObject);
            }

#if LS_HAS_NGO
            NetworkManager[] leftoverManagers = UnityEngine.Object.FindObjectsByType<NetworkManager>();
            for (int i = 0; i < leftoverManagers.Length; i++)
            {
                if (leftoverManagers[i] != null)
                {
                    if (leftoverManagers[i].IsListening && !leftoverManagers[i].ShutdownInProgress)
                        leftoverManagers[i].Shutdown();
                    UnityEngine.Object.Destroy(leftoverManagers[i].gameObject);
                }
            }
#endif

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            yield return null;
        }

        private GameObject ResolveOrBuildPlayerPrefab(GameObject basePlayerPrefab, out bool usedRuntimeClone)
        {
            usedRuntimeClone = false;
            if (basePlayerPrefab == null)
                return null;

            bool hasPingBridge = basePlayerPrefab.GetComponent<CoopPingNetworkBridge>() != null;
            if (hasPingBridge)
                return basePlayerPrefab;

            var holder = new GameObject("S035_RuntimePlayerPrefabHolder");
            holder.SetActive(false);
            _extraObjects.Add(holder);

            GameObject clone = UnityEngine.Object.Instantiate(basePlayerPrefab, holder.transform);
            clone.name = "S035_PF_Net_CoopPlayer";
            clone.AddComponent<CoopPingNetworkBridge>();
            clone.SetActive(true);
            usedRuntimeClone = true;
            return clone;
        }

        private CoopNetworkBootstrap SpawnBootstrapInstance(
            string instanceName,
            bool registerSingleton,
            GameObject playerPrefabOverride,
            bool omitPrefabsList)
        {
#if UNITY_EDITOR && LS_HAS_NGO
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefab, $"Missing bootstrap prefab at {BootstrapPrefabPath}");

            bool prevActive = prefab.activeSelf;
            prefab.SetActive(false);
            GameObject instance;
            try
            {
                instance = UnityEngine.Object.Instantiate(prefab);
            }
            finally
            {
                prefab.SetActive(prevActive);
            }

            instance.name = instanceName;
            var boot = instance.GetComponent<CoopNetworkBootstrap>();
            var nm = instance.GetComponent<NetworkManager>();
            var utp = instance.GetComponent<UnityTransport>();

            if (omitPrefabsList && nm != null && nm.NetworkConfig != null)
            {
                nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Clear();
                if (playerPrefabOverride != null)
                    nm.NetworkConfig.PlayerPrefab = playerPrefabOverride;
            }

            boot.ConfigureForIsolatedTest(
                nm,
                utp,
                omitPrefabsList ? null : boot.NetworkPrefabsList,
                playerPrefabOverride != null ? playerPrefabOverride : boot.PlayerPrefab,
                boot.ThemeCatalog,
                enableSceneManagement: false,
                registerAsSingleton: registerSingleton);

            instance.SetActive(true);
            boot.EnsureInitialized();
            _bootstraps.Add(boot);
            return boot;
#else
            Assert.Fail("S035 4P NGO tests require UNITY_EDITOR and LS_HAS_NGO.");
            return null;
#endif
        }

#if LS_HAS_NGO
        private IEnumerator StartFourPlayerPingSession(
            ushort port,
            Func<float> hostTimeProvider,
            List<CoopPingNetworkBridge> outBridges,
            List<CoopWorldPingMarkerPool> outPools,
            List<CoopNetworkBootstrap> outClients)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefabAsset);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S035_Host", registerSingleton: true, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            Assert.IsTrue(host.StartCoopHost(port), "Host failed to start.");
            yield return null;

            for (int i = 0; i < 3; i++)
            {
                CoopNetworkBootstrap client = SpawnBootstrapInstance($"S035_Client_{i + 2}", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
                Assert.IsTrue(client.StartCoopClient("127.0.0.1", port), $"Client {i + 2} failed to start.");
                outClients.Add(client);
            }

            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == 4
                    && host.NetworkManager.LocalClient != null
                    && host.NetworkManager.LocalClient.PlayerObject != null;

                for (int i = 0; i < 3 && ready; i++)
                {
                    CoopNetworkBootstrap c = outClients[i];
                    if (c.SessionState != CoopNetworkSessionState.ClientConnected ||
                        c.NetworkManager.LocalClient == null ||
                        c.NetworkManager.LocalClient.PlayerObject == null)
                    {
                        ready = false;
                    }
                }

                if (ready)
                    break;
                yield return null;
            }

            Assert.AreEqual(4, host.ConnectedClientCount, "All 4 NGO peers must connect.");

            CoopPingNetworkBridge hostBridge = host.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopPingNetworkBridge>();
            Assert.IsNotNull(hostBridge, "Host PlayerObject must carry CoopPingNetworkBridge.");

            var hostPoolGo = new GameObject("S035_HostPingPool");
            _extraObjects.Add(hostPoolGo);
            var hostPool = hostPoolGo.AddComponent<CoopWorldPingMarkerPool>();

            hostBridge.BindStandalone(
                isHost: true,
                clientSlotResolver: cid =>
                {
                    if (cid == NetworkManager.ServerClientId) return 1;
                    for (int idx = 0; idx < outClients.Count; idx++)
                    {
                        if (outClients[idx].NetworkManager != null && outClients[idx].NetworkManager.LocalClientId == cid)
                            return idx + 2;
                    }
                    return 0;
                },
                timeProvider: hostTimeProvider,
                markerPool: hostPool);

            outBridges.Add(hostBridge);
            outPools.Add(hostPool);

            for (int i = 0; i < 3; i++)
            {
                CoopNetworkBootstrap client = outClients[i];
                CoopPingNetworkBridge clientBridge = client.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopPingNetworkBridge>();
                Assert.IsNotNull(clientBridge, $"Client {i + 2} PlayerObject must carry CoopPingNetworkBridge.");

                var poolGo = new GameObject($"S035_Client{i + 2}PingPool");
                _extraObjects.Add(poolGo);
                var pool = poolGo.AddComponent<CoopWorldPingMarkerPool>();

                clientBridge.BindStandalone(isHost: false, markerPool: pool);
                outBridges.Add(clientBridge);
                outPools.Add(pool);
            }
        }
#endif

        [UnityTest]
        public IEnumerator S035_WP04_FourPlayer_PingBroadcast_VisibleAcrossHostAndAllClients()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            float simTime = 10.0f;
            var bridges = new List<CoopPingNetworkBridge>(4);
            var pools = new List<CoopWorldPingMarkerPool>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            yield return StartFourPlayerPingSession(8250, () => simTime, bridges, pools, clients);

            TacticalPingPacket client2Ping = TacticalPingPacket.FromWorldPosition(
                playerSlot: 1,
                type: TacticalPingType.PowerRelay,
                worldX: 14.5f,
                worldY: 1.5f,
                worldZ: -22.0f,
                targetEntityId: 77);

            Assert.IsTrue(bridges[1].SubmitPing(in client2Ping));

            float deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool allReceived = true;
                for (int i = 0; i < bridges.Count; i++)
                {
                    if (bridges[i].ReceivedPingCount < 1)
                    {
                        allReceived = false;
                        break;
                    }
                }
                if (allReceived)
                    break;
                yield return null;
            }

            for (int i = 0; i < bridges.Count; i++)
            {
                Assert.AreEqual(1, bridges[i].ReceivedPingCount, $"Peer {i} must receive the broadcast ping.");
                Assert.AreEqual(TacticalPingType.PowerRelay, bridges[i].LastReceivedPacket.Type);
                Assert.AreEqual(1, bridges[i].LastReceivedPacket.PlayerSlot);
                Assert.AreEqual((ushort)77, bridges[i].LastReceivedPacket.TargetEntityId);
                Assert.AreEqual(1, pools[i].ActiveMarkerCount, $"Peer {i} marker pool must display active ping.");
            }
#else
            Assert.Fail("S035 4P NGO tests require UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S035_WP04_HostAntiSpam_RejectsFourthPingWithin4Seconds_AndRecovers()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            float simTime = 50.0f;
            var bridges = new List<CoopPingNetworkBridge>(4);
            var pools = new List<CoopWorldPingMarkerPool>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            yield return StartFourPlayerPingSession(8255, () => simTime, bridges, pools, clients);

            CoopPingNetworkBridge hostBridge = bridges[0];
            CoopPingNetworkBridge p3Bridge = bridges[2];

            for (int i = 0; i < 4; i++)
            {
                TacticalPingPacket pkt = TacticalPingPacket.FromWorldPosition(2, TacticalPingType.NeedAmmo, i * 2f, 0f, 5f);
                p3Bridge.SubmitPing(in pkt);
                simTime += 0.2f;
            }

            float deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline && hostBridge.RejectedSpamCount < 1)
                yield return null;

            Assert.AreEqual(3, hostBridge.AcceptedBroadcastCount, "Host must accept exactly 3 pings within 4.0s.");
            Assert.AreEqual(1, hostBridge.RejectedSpamCount, "Host must reject the 4th ping within 4.0s.");

            float waitSync = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < waitSync && bridges[3].ReceivedPingCount < 3)
                yield return null;
            Assert.AreEqual(3, bridges[3].ReceivedPingCount);

            // Advance past 4.0s window from first ping -> 5th ping must be accepted
            simTime += 4.2f;
            TacticalPingPacket recovered = TacticalPingPacket.FromWorldPosition(2, TacticalPingType.Exfil, 10f, 0f, 10f);
            p3Bridge.SubmitPing(in recovered);

            deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline && hostBridge.AcceptedBroadcastCount < 4)
                yield return null;

            Assert.AreEqual(4, hostBridge.AcceptedBroadcastCount, "Rate limiter must recover after 4.0s window elapses.");
#else
            Assert.Fail("S035 4P NGO tests require UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S035_WP02_ContextSmartRaycastPing_ClassifiesAllTargetCategories_AndPreservesMouseLookOnWheelRelease()
        {
            var rigGo = new GameObject("S035_RaycastRig");
            _extraObjects.Add(rigGo);

            var camGo = new GameObject("S035_RaycastCam");
            camGo.transform.SetParent(rigGo.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.position = Vector3.zero;
            camGo.transform.rotation = Quaternion.identity;

            var pool = rigGo.AddComponent<CoopWorldPingMarkerPool>();
            pool.Configure(null, cam);
            var bridge = rigGo.AddComponent<CoopPingNetworkBridge>();
            bridge.BindStandalone(isHost: true, markerPool: pool);

            var playerGo = new GameObject("S035_RaycastPlayer");
            _extraObjects.Add(playerGo);
            playerGo.transform.position = new Vector3(-20f, 0f, -20f);
            CoopPlayerController player = playerGo.AddComponent<CoopPlayerController>();
            player.enabled = false;

            var wheel = rigGo.AddComponent<CoopPingWheelController>();
            wheel.Configure(cam, player, bridge, pool, localPlayerSlot: 0);

            var targetGo = new GameObject("TargetProp");
            _extraObjects.Add(targetGo);
            targetGo.transform.position = new Vector3(0f, 0f, 10f);
            BoxCollider box = targetGo.AddComponent<BoxCollider>();

            // 1. HighThreat (Zombie / Boss)
            targetGo.AddComponent<CoopZombieAgent>();
            wheel.ExecuteContextPing();
            Assert.AreEqual(TacticalPingType.HighThreat, bridge.LastReceivedPacket.Type);
            UnityEngine.Object.DestroyImmediate(targetGo.GetComponent<CoopZombieAgent>());

            // 2. PowerRelay (Power Generator / Door)
            targetGo.AddComponent<CoopPowerGenerator>();
            wheel.ExecuteContextPing();
            Assert.AreEqual(TacticalPingType.PowerRelay, bridge.LastReceivedPacket.Type);
            UnityEngine.Object.DestroyImmediate(targetGo.GetComponent<CoopPowerGenerator>());

            // 3. NeedAmmo (Perk Machine / Supply)
            targetGo.AddComponent<CoopPerkMachine>();
            wheel.ExecuteContextPing();
            Assert.AreEqual(TacticalPingType.NeedAmmo, bridge.LastReceivedPacket.Type);
            UnityEngine.Object.DestroyImmediate(targetGo.GetComponent<CoopPerkMachine>());

            // 4. Exfil (Exfil Radio)
            bridge.RateLimiter.Reset();
            targetGo.AddComponent<CoopExfilRadio>();
            wheel.ExecuteContextPing();
            Assert.AreEqual(TacticalPingType.Exfil, bridge.LastReceivedPacket.Type);
            UnityEngine.Object.DestroyImmediate(targetGo.GetComponent<CoopExfilRadio>());

            // 5. Default Terrain/Surface -> GroupUp
            bridge.RateLimiter.Reset();
            targetGo.name = "AsphaltFloor";
            wheel.ExecuteContextPing();
            Assert.AreEqual(TacticalPingType.GroupUp, bridge.LastReceivedPacket.Type);

            // 6. Hold >= 0.18s opens radial wheel, selects slice, and restores cursor lock state on release
            bridge.ResetSession();
            player.SetCursorLock(true);
            Assert.IsTrue(player.CursorLocked);

            wheel.BeginPingInput();
            wheel.StepPingInput(0.10f, Vector2.zero);
            Assert.IsFalse(wheel.IsWheelOpen, "Wheel must not open before 0.18s.");

            wheel.StepPingInput(0.10f, new Vector2(0f, 0.8f)); // 0 deg => NeedHelp
            Assert.IsTrue(wheel.IsWheelOpen, "Wheel must open at >= 0.18s.");
            Assert.IsFalse(player.CursorLocked, "Mouse-look lock must pause while radial wheel is open.");
            Assert.IsTrue(wheel.HasHoveredSlice);
            Assert.AreEqual(TacticalPingType.NeedHelp, wheel.HoveredSlice);

            wheel.EndPingInput();
            Assert.IsFalse(wheel.IsWheelOpen);
            Assert.AreEqual(TacticalPingType.NeedHelp, bridge.LastReceivedPacket.Type);
            Assert.IsTrue(player.CursorLocked, "Mouse-look lock state must be preserved on release.");
            if (!Application.isBatchMode)
            {
                Assert.AreEqual(CursorLockMode.Locked, Cursor.lockState, "Mouse-look lock state must be preserved on release.");
                Assert.IsFalse(Cursor.visible);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator S035_WP03_MarkerPool_ClampsOffscreenEdges_ExpiresAt8Seconds_AndRecyclesFifo()
        {
            var hostGo = new GameObject("S035_MarkerPoolHost");
            _extraObjects.Add(hostGo);

            var camGo = new GameObject("S035_MarkerCam");
            _extraObjects.Add(camGo);
            Camera cam = camGo.AddComponent<Camera>();
            cam.pixelRect = new Rect(0f, 0f, 1280f, 720f);
            camGo.transform.position = Vector3.zero;
            camGo.transform.rotation = Quaternion.identity;

            var pool = hostGo.AddComponent<CoopWorldPingMarkerPool>();
            pool.Configure(null, cam, CoopWorldPingMarkerPool.DefaultEdgePaddingPixels);

            // Behind camera target -> clamped cleanly inside screen padding
            TacticalPingPacket behindPkt = TacticalPingPacket.FromWorldPosition(0, TacticalPingType.HighThreat, 12f, 0f, -15f);
            pool.AddOrUpdatePing(in behindPkt, CoopWorldPingMarkerPool.DefaultLifetimeSeconds);
            pool.StepMarkers(0.016f, cam);

            Assert.AreEqual(1, pool.ActiveMarkerCount);
            Assert.IsTrue(pool.TryGetActiveMarker(0, out ActivePingMarkerView view));
            Assert.IsTrue(view.IsClampedToEdge, "Offscreen/behind marker must clamp to screen edge.");
            Assert.GreaterOrEqual(view.ScreenPosition.x, CoopWorldPingMarkerPool.DefaultEdgePaddingPixels - 0.1f);
            Assert.LessOrEqual(view.ScreenPosition.x, cam.pixelWidth - CoopWorldPingMarkerPool.DefaultEdgePaddingPixels + 0.1f);
            Assert.GreaterOrEqual(view.ScreenPosition.y, CoopWorldPingMarkerPool.DefaultEdgePaddingPixels - 0.1f);
            Assert.LessOrEqual(view.ScreenPosition.y, cam.pixelHeight - CoopWorldPingMarkerPool.DefaultEdgePaddingPixels + 0.1f);

            // 8.0s expiration
            pool.StepMarkers(8.05f, cam);
            Assert.AreEqual(0, pool.ActiveMarkerCount, "Marker must expire after 8.0s.");
            Assert.AreEqual(1, pool.ExpiredCount);

            // Per-player FIFO cap (max 4 active per player)
            for (int i = 0; i < 6; i++)
            {
                TacticalPingPacket p = TacticalPingPacket.FromWorldPosition(0, (TacticalPingType)(i % 6), i * 3f, 0f, 20f);
                pool.AddOrUpdatePing(in p);
            }

            Assert.AreEqual(4, pool.ActiveMarkerCount, "Player slot must keep at most 4 active markers via FIFO recycling.");
            Assert.AreEqual(2, pool.RecycledCount);

            yield return null;
        }

        [UnityTest]
        public IEnumerator S035_WP05_AcceptedPing_DispatchesTier2AudioCallout_AndDirectionalSubtitle()
        {
            var hostGo = new GameObject("S035_AudioSubtitleHost");
            _extraObjects.Add(hostGo);

            var audio = hostGo.AddComponent<CoopPriorityAudioDirector>();
            var pool = hostGo.AddComponent<CoopWorldPingMarkerPool>();
            var hud = hostGo.AddComponent<CoopZombiesHud>();
            var bridge = hostGo.AddComponent<CoopPingNetworkBridge>();

            var listenerGo = new GameObject("S035_Listener");
            _extraObjects.Add(listenerGo);
            listenerGo.transform.position = Vector3.zero;

            bridge.BindStandalone(
                isHost: true,
                markerPool: pool,
                audioDirector: audio,
                hud: hud,
                listenerTransform: listenerGo.transform);

            TacticalPingPacket pkt = TacticalPingPacket.FromWorldPosition(
                playerSlot: 1,
                type: TacticalPingType.Exfil,
                worldX: 25f,
                worldY: 0f,
                worldZ: 25f);

            Assert.IsTrue(bridge.SubmitPing(in pkt));
            Assert.AreEqual(1, audio.TacticalPingCalloutsPlayedCount);
            Assert.AreEqual(TacticalPingType.Exfil, audio.LastTacticalPingType);
            Assert.GreaterOrEqual(audio.LastPlayedSlotIndex, 0);
            Assert.AreEqual(AudioPriorityTier.CombatFeedback, audio.Allocator.GetSlotTier(audio.LastPlayedSlotIndex));

            Assert.AreEqual("[P2 · NE] EXFIL", hud.ActivePingSubtitle);
            Assert.AreEqual("[P2 · NE] EXFIL", bridge.LastSubtitleEmitted);

            yield return null;
        }

        [UnityTest]
        public IEnumerator S035_WP03_MarkerProjection_ZeroBytesPerFrameSteadyStateGc()
        {
            var hostGo = new GameObject("S035_GcHost");
            _extraObjects.Add(hostGo);

            var camGo = new GameObject("S035_GcCam");
            _extraObjects.Add(camGo);
            Camera cam = camGo.AddComponent<Camera>();
            camGo.transform.position = Vector3.zero;

            var pool = hostGo.AddComponent<CoopWorldPingMarkerPool>();
            pool.Configure(null, cam);

            for (int i = 0; i < 4; i++)
            {
                TacticalPingPacket pkt = TacticalPingPacket.FromWorldPosition((byte)i, (TacticalPingType)i, i * 5f, 1f, 15f);
                pool.AddOrUpdatePing(in pkt, 30f);
            }

            // Warm-up projection frames so TMP/UI buffers are completely primed
            for (int f = 0; f < 5; f++)
            {
                pool.StepMarkers(0.016f, cam);
                yield return null;
            }

            Assert.That(() =>
            {
                pool.StepMarkers(0.016f, cam);
            }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
        }
    }
}
