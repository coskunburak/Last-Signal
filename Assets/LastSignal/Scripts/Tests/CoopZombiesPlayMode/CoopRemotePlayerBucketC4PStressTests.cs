using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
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
    /// Production Bucket C Verification Suite (S024-T04):
    /// Live 4-Player (1 Host + 3 Clients) Unity NGO 2.12.0 stress verification under
    /// 130-150 ms RTT, 12-15 ms jitter, and 2% packet loss across full 531 B (4P + 40Z) snapshots,
    /// redundant 42 B client inputs, 3P puppet interpolation, Overclock/Weapon/Flashlight/Flags sync,
    /// remote firing VFX, escrow command idempotency, and mid-match disconnect resilience.
    /// </summary>
    [TestFixture]
    public sealed class CoopRemotePlayerBucketC4PStressTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private const string TelemetryOutputRelativePath = "Docs/06_Implementation_Records/S024_Remote_Player_3P_Interpolation/Evidence/S024_BucketC_4P_Telemetry.json";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopGoreSettings.ResetForTests();

            Scene isolated = SceneManager.CreateScene($"S024_BucketC_{++_sceneSeq}");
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

            CoopNetworkBootstrap[] lingering = UnityEngine.Object.FindObjectsByType<CoopNetworkBootstrap>();
            bool destroyedAny = false;
            for (int i = 0; i < lingering.Length; i++)
            {
                CoopNetworkBootstrap candidate = lingering[i];
                if (candidate != null &&
                    !_bootstraps.Contains(candidate) &&
                    candidate.SessionState == CoopNetworkSessionState.Idle)
                {
                    UnityEngine.Object.Destroy(candidate.gameObject);
                    destroyedAny = true;
                }
            }
            if (destroyedAny)
                yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDownAsync()
        {
            CoopGoreSettings.ResetForTests();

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
            for (int frame = 0; frame < 24; frame++)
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

            yield return null;
        }

        private CoopNetworkBootstrap SpawnBootstrapInstance(string instanceName, bool registerSingleton)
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

            boot.ConfigureForIsolatedTest(
                nm,
                utp,
                boot.NetworkPrefabsList,
                boot.PlayerPrefab,
                boot.ThemeCatalog,
                enableSceneManagement: false,
                registerAsSingleton: registerSingleton);

            instance.SetActive(true);
            boot.EnsureInitialized();
            _bootstraps.Add(boot);
            return boot;
#else
            Assert.Fail("Bucket C 4P NGO stress tests require UNITY_EDITOR and LS_HAS_NGO.");
            return null;
#endif
        }

        private static ushort FindFreeUdpPort(ushort preferredPort)
        {
            try
            {
                using (var probe = new UdpClient(preferredPort))
                {
                    return preferredPort;
                }
            }
            catch
            {
                using (var probe = new UdpClient(0))
                {
                    return (ushort)((IPEndPoint)probe.Client.LocalEndPoint).Port;
                }
            }
        }

        private static List<ZombieReplicationState> BuildTestZombiePack(int count, uint tick)
        {
            var list = new List<ZombieReplicationState>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(new ZombieReplicationState(
                    entityId: 200 + i,
                    archetype: (ZombieArchetype)(i % 6),
                    posX: (i % 10) * 2.5f - 12f + Mathf.Sin(tick * 0.05f + i) * 0.4f,
                    posY: 0f,
                    posZ: 14f + (i / 10) * 3.5f,
                    yawDeg: (i * 29f + tick * 3f) % 360f,
                    animState: ZombieAnimState.Run,
                    dismemberMask: (byte)(i % 4 == 0 ? DismemberFlags.LArm : 0),
                    healthRatioByte: 255));
            }
            return list;
        }

        private static void PumpReliableCommands(ICoopNetworkTransport transport, CoopWeaponNetworkBridge bridge, byte[] rxScratch)
        {
            while (transport.TryDequeueReliableCommand(rxScratch, out int bytesRead, out ulong senderClientId))
            {
                var span = new ReadOnlySpan<byte>(rxScratch, 0, bytesRead);
                if (CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body))
                    bridge.HandleInboundReliableCommand(senderClientId, in hdr, body);
            }
        }

        [UnityTest]
        public IEnumerator BucketC_4P_LiveNgo_150msRtt_2PctLoss_FullSquad3PSync_AndTelemetryReceipt()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7951);
            CoopNetworkSimulationProfile hostSimProfile = CoopNetworkSimulationProfile.BucketCHighLatency.WithSeed(2026);
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S024_BucketC_Host", registerSingleton: true);
            host.ConfigureHeartbeatSettings(0.25f, 12.0f);
            host.ConfigureNetworkSimulation(in hostSimProfile);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < clients.Length; i++)
            {
                CoopNetworkSimulationProfile clientSimProfile = CoopNetworkSimulationProfile.BucketCHighLatency.WithSeed(3000 + i * 17);
                clients[i] = SpawnBootstrapInstance($"S024_BucketC_Client_{i + 2}", registerSingleton: false);
                clients[i].ConfigureHeartbeatSettings(0.25f, 12.0f);
                clients[i].ConfigureNetworkSimulation(in clientSimProfile);
                Assert.IsTrue(clients[i].StartCoopClient("127.0.0.1", port));
            }

            float connectDeadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < connectDeadline)
            {
                bool ready = host.ConnectedClientCount == 4;
                for (int i = 0; i < clients.Length; i++)
                {
                    if (clients[i].SessionState != CoopNetworkSessionState.ClientConnected)
                        ready = false;
                }
                if (ready)
                    break;
                yield return null;
            }

            Assert.AreEqual(4, host.ConnectedClientCount, "All 4 players (1 Host + 3 Clients) must connect under 150ms/2% sim.");

            var slotSet = new HashSet<int> { 1 };
            var clientSlots = new byte[3];
            for (int i = 0; i < clients.Length; i++)
            {
                byte slot = (byte)Mathf.Clamp(clients[i].ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
                Assert.AreNotEqual(1, slot);
                Assert.IsTrue(slotSet.Add(slot), $"Duplicate slot {slot} assigned across 4P squad.");
                clientSlots[i] = slot;
            }

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostAuthority = new CoopHostMovementAuthority();
            hostAuthority.RegisterSlot(1, new Vec3(0f, 0f, 0f), 0f, 0f);
            for (int i = 0; i < clients.Length; i++)
                hostAuthority.RegisterSlot(clientSlots[i], new Vec3((clientSlots[i] - 2) * 2.5f, 0f, -2f), 0f, 0f);
            hostAuthority.SetAuthoritativeBleeding(clientSlots[1], true);

            var hostBroadcasterGo = new GameObject("BucketC_HostBroadcaster");
            var hostReceiverGo = new GameObject("BucketC_HostReceiver");
            var hostBridgeGo = new GameObject("BucketC_HostBridge");
            var hostRemoteMgrGo = new GameObject("BucketC_HostRemoteMgr");
            var hostVfxGo = new GameObject("BucketC_HostVfx");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(hostReceiverGo);
            _extraObjects.Add(hostBridgeGo);
            _extraObjects.Add(hostRemoteMgrGo);
            _extraObjects.Add(hostVfxGo);

            var hostVfxPool = hostVfxGo.AddComponent<CoopVfxPoolManager>();
            hostVfxPool.Initialize(null);
            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var hostReceiver = hostReceiverGo.AddComponent<CoopSnapshotReceiver>();
            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var hostRemoteMgr = hostRemoteMgrGo.AddComponent<CoopRemotePlayerManager>();
            var hostValidator = new CoopHostLagCompValidator(new LagCompensationBuffer(16), catalog);

            hostBroadcaster.Bind(host.ActiveTransport);
            hostBridge.Bind(host.ActiveTransport, hostValidator);
            hostRemoteMgr.Bind(hostReceiver, hostBridge, null, hostVfxPool, catalog, localPlayerSlot: 1);

            var clientPreds = new CoopPlayerPredictionController[3];
            var clientReceivers = new CoopSnapshotReceiver[3];
            var clientBridges = new CoopWeaponNetworkBridge[3];
            var clientRemoteMgrs = new CoopRemotePlayerManager[3];
            var clientVfxPools = new CoopVfxPoolManager[3];

            for (int i = 0; i < 3; i++)
            {
                byte slot = clientSlots[i];
                var playerGo = new GameObject($"BucketC_ClientPlayer_P{slot}");
                var camRootGo = new GameObject("VisualCameraRoot");
                camRootGo.transform.SetParent(playerGo.transform, false);
                camRootGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
                var rxGo = new GameObject($"BucketC_ClientReceiver_P{slot}");
                var brGo = new GameObject($"BucketC_ClientBridge_P{slot}");
                var mgrGo = new GameObject($"BucketC_ClientRemoteMgr_P{slot}");
                var vfxGo = new GameObject($"BucketC_ClientVfx_P{slot}");
                _extraObjects.Add(playerGo);
                _extraObjects.Add(rxGo);
                _extraObjects.Add(brGo);
                _extraObjects.Add(mgrGo);
                _extraObjects.Add(vfxGo);

                clientVfxPools[i] = vfxGo.AddComponent<CoopVfxPoolManager>();
                clientVfxPools[i].Initialize(null);

                clientPreds[i] = playerGo.AddComponent<CoopPlayerPredictionController>();
                clientPreds[i].SetSimulationEnvironmentOptions(useCharacterControllerMove: false, floorHeightY: 0f, enforceFloorClamp: true);
                clientPreds[i].Configure(null, null, camRootGo.transform, clients[i].ActiveTransport, slot);

                clientReceivers[i] = rxGo.AddComponent<CoopSnapshotReceiver>();
                clientReceivers[i].Bind(clients[i].ActiveTransport);
                clientPreds[i].BindSnapshotReceiver(clientReceivers[i]);

                clientBridges[i] = brGo.AddComponent<CoopWeaponNetworkBridge>();
                clientBridges[i].Bind(clients[i].ActiveTransport, validator: null);

                clientRemoteMgrs[i] = mgrGo.AddComponent<CoopRemotePlayerManager>();
                clientRemoteMgrs[i].Bind(clientReceivers[i], clientBridges[i], null, clientVfxPools[i], catalog, localPlayerSlot: slot);
            }

            uint currentTick = 0u;
            hostBroadcaster.SetExternalStateCollector((playersOut, zombiesOut) =>
            {
                // Host Slot 1: rotating through 350 -> 10 deg yaw wraparound, Overclock Tier1, Flashlight + Ads
                playersOut.Add(new PlayerSnapshotState(
                    slot: 1,
                    posX: Mathf.Min(12f, currentTick * 0.08f),
                    posY: 0f,
                    posZ: -2.0f,
                    yawDeg: (340f + currentTick * 1.5f) % 360f,
                    pitchDeg: 14f,
                    stance: (byte)PlayerSnapshotStance.Sprinting,
                    activeWeaponSlot: 3, // wpn_m870_pump
                    isDowned: false,
                    ackInputTickLow: (byte)(currentTick & 0xFFu),
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier1,
                    flags: PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Ads));

                for (int i = 0; i < 3; i++)
                {
                    byte slot = clientSlots[i];
                    if (hostAuthority.TryGetRemoteHostState(slot, out CoopRemotePlayerHostState rs))
                    {
                        playersOut.Add(new PlayerSnapshotState(
                            rs.Slot,
                            rs.Position.X,
                            rs.Position.Y,
                            rs.Position.Z,
                            rs.YawDeg,
                            rs.PitchDeg,
                            (byte)rs.Stance,
                            rs.WeaponIndex,
                            (rs.Flags & PlayerSnapshotFlags.Downed) != 0,
                            (byte)(rs.LastProcessedInputTick & 0xFFu),
                            rs.LastProcessedInputTick > 0u,
                            rs.OverclockTier,
                            rs.Flags));
                    }
                }

                List<ZombieReplicationState> zPack = BuildTestZombiePack(CoopSnapshotCodec.MaxZombies, currentTick);
                for (int z = 0; z < zPack.Count; z++)
                    zombiesOut.Add(zPack[z]);
            });

            byte[] inputRxScratch = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            byte[] cmdRxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];

            byte[] weaponIndices = { 4, 5, 6 }; // carbine, mk14, arc_disruptor
            OverclockTier[] ocTiers = { OverclockTier.Tier1, OverclockTier.Tier2, OverclockTier.Tier3 };
            float[] clientPitches = { -24f, 18f, -10f };
            bool[] clientCrouching = { false, true, false };
            bool[] clientReloading = { false, false, true };

            const int streamTicks = 120; // 4.0 seconds @ 30Hz
            for (uint t = 1u; t <= streamTicks; t++)
            {
                currentTick = t;

                for (int i = 0; i < 3; i++)
                {
                    byte meta = CoopMovementInputFrame.PackPresentationMeta(
                        weaponIndices[i],
                        ocTiers[i],
                        isFlashlightOn: true,
                        isReloading: clientReloading[i],
                        isCrouching: clientCrouching[i]);

                    var frame = new CoopMovementInputFrame(
                        tick: t,
                        moveX: (i == 0 ? 0.3f : 0f),
                        moveZ: 0.9f,
                        yawDeg: (345f + t * 2.0f + i * 35f) % 360f,
                        pitchDeg: clientPitches[i],
                        flags: CoopMovementInputFlags.Aiming,
                        deltaTime: CoopSnapshotCodec.FixedTickStepSeconds,
                        presentationMeta: meta);

                    clientPreds[i].RecordAndPredict(in frame);
                    clientPreds[i].SendRedundantInputsIfReady();
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                }

                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);

                while (host.ActiveTransport.TryDequeueRawInput(inputRxScratch, out int bytesRead, out ulong senderClientId))
                {
                    if (host.ActiveTransport.TryGetAssignedSlot(senderClientId, out int authSlot))
                    {
                        hostAuthority.ProcessRedundantInputPacket(
                            authSlot,
                            new ReadOnlySpan<byte>(inputRxScratch, 0, bytesRead),
                            out _);
                    }
                }

                hostBroadcaster.TickBroadcast(t);
                if (!hostBroadcaster.LastEncodedFrame.IsEmpty)
                    hostReceiver.TryIngestRawSnapshot(hostBroadcaster.LastEncodedFrame, out _);

                for (int i = 0; i < 3; i++)
                    clientReceivers[i].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);

                // Fire commands on ticks 45 & 75 from all 4 players -> broadcast 3P muzzle flashes!
                if (t == 45u || t == 75u)
                {
                    hostBridge.BroadcastHostShotVfx(
                        shotId: 700u + t,
                        hostSlot: 1,
                        tick: (int)t,
                        origin: new Vector3(1f, 1.5f, -2f),
                        direction: Vector3.forward,
                        weaponId: CoopWeaponIndexMap.FromByte(3),
                        overclockTier: OverclockTier.Tier1,
                        ammoMod: AmmoModType.None,
                        isAiming: true,
                        maxRangeMeters: 45f);

                    for (int i = 0; i < 3; i++)
                    {
                        clientBridges[i].SubmitFireCommand(
                            shotId: (uint)(800 + i * 100 + t),
                            playerSlot: clientSlots[i],
                            clientTick: (int)t,
                            eyeOrigin: new Vector3(0f, 1.5f, 0f),
                            eyeDirection: Vector3.forward,
                            weaponId: CoopWeaponIndexMap.FromByte(weaponIndices[i]),
                            overclockTier: ocTiers[i],
                            ammoMod: AmmoModType.None,
                            isAiming: true,
                            hasDeadEye: false,
                            hasHollowPoint: false,
                            maxRangeMeters: 95f);
                    }
                }

                PumpReliableCommands(host.ActiveTransport, hostBridge, cmdRxScratch);
                for (int i = 0; i < 3; i++)
                    PumpReliableCommands(clients[i].ActiveTransport, clientBridges[i], cmdRxScratch);

                yield return null;
            }

            // Drain simulated 150ms RTT pipeline cleanly.
            for (int drain = 0; drain < 20; drain++)
            {
                currentTick++;
                for (int i = 0; i < 3; i++)
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);

                hostBroadcaster.TickBroadcast(currentTick);
                if (!hostBroadcaster.LastEncodedFrame.IsEmpty)
                    hostReceiver.TryIngestRawSnapshot(hostBroadcaster.LastEncodedFrame, out _);

                for (int i = 0; i < 3; i++)
                {
                    clientReceivers[i].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                    PumpReliableCommands(clients[i].ActiveTransport, clientBridges[i], cmdRxScratch);
                }
                PumpReliableCommands(host.ActiveTransport, hostBridge, cmdRxScratch);
                yield return null;
            }

            // 1. Verify Host renders 3 remote client puppets (slots 2, 3, 4) and skips slot 1.
            Assert.AreEqual(3, hostRemoteMgr.GetActivePresenterCount(), "Host must render 3 remote puppets (slots 2,3,4).");
            Assert.IsFalse(hostRemoteMgr.TryGetPresenter(1, out _));
            hostRemoteMgr.ForceInterpolateAll(hostRemoteMgr.LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble);

            for (int i = 0; i < 3; i++)
            {
                byte remoteSlot = clientSlots[i];
                Assert.IsTrue(hostRemoteMgr.TryGetPresenter(remoteSlot, out CoopRemotePlayerPresenter hostPuppet));
                Assert.IsTrue(hostPuppet.HasInterpolatedState);
                Assert.AreEqual(weaponIndices[i], hostPuppet.ActiveWeaponIndex);
                Assert.AreEqual(ocTiers[i], hostPuppet.ActiveOverclockTier);
                Assert.IsTrue(hostPuppet.IsFlashlightActive);
                Assert.AreEqual(clientPitches[i], hostPuppet.CurrentAppliedPitchDeg, 1.5f);
                Assert.GreaterOrEqual(hostPuppet.MuzzleFlashCount, 1L, $"Host puppet P{remoteSlot} must observe remote firing VFX.");
            }

            // 2. Verify all 3 Clients render 3 remote puppets (never their own local slot) under 150ms RTT / 2% loss.
            for (int c = 0; c < 3; c++)
            {
                byte ownSlot = clientSlots[c];
                Assert.GreaterOrEqual(clientReceivers[c].AcceptedSnapshotCount, 80L,
                    $"Client P{ownSlot} must accept >= 80 snapshots over 120 ticks at 2% loss.");
                Assert.AreEqual(531, clientReceivers[c].LastAcceptedBytes, "Full 4P + 40Z snapshot must be exact 531 B.");
                Assert.AreEqual(3, clientRemoteMgrs[c].GetActivePresenterCount(),
                    $"Client P{ownSlot} must render 3 remote puppets.");
                Assert.IsFalse(clientRemoteMgrs[c].TryGetPresenter(ownSlot, out _));

                clientRemoteMgrs[c].ForceInterpolateAll(clientRemoteMgrs[c].LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble);

                Assert.IsTrue(clientRemoteMgrs[c].TryGetPresenter(1, out CoopRemotePlayerPresenter hostPuppetOnClient));
                Assert.IsTrue(hostPuppetOnClient.HasInterpolatedState);
                Assert.AreEqual(3, hostPuppetOnClient.ActiveWeaponIndex);
                Assert.AreEqual(OverclockTier.Tier1, hostPuppetOnClient.ActiveOverclockTier);
                Assert.IsTrue(hostPuppetOnClient.IsFlashlightActive);
                Assert.AreEqual(14f, hostPuppetOnClient.CurrentAppliedPitchDeg, 1.5f);
                Assert.GreaterOrEqual(hostPuppetOnClient.MuzzleFlashCount, 1L,
                    $"Client P{ownSlot} must observe Host P1 muzzle flash.");

                for (int other = 0; other < 3; other++)
                {
                    if (other == c) continue;
                    byte otherSlot = clientSlots[other];
                    Assert.IsTrue(clientRemoteMgrs[c].TryGetPresenter(otherSlot, out CoopRemotePlayerPresenter peerPuppet));
                    Assert.IsTrue(peerPuppet.HasInterpolatedState);
                    Assert.AreEqual(weaponIndices[other], peerPuppet.ActiveWeaponIndex);
                    Assert.AreEqual(ocTiers[other], peerPuppet.ActiveOverclockTier);
                    Assert.GreaterOrEqual(peerPuppet.MuzzleFlashCount, 1L);
                }
            }

            // 3. Verify simulated packet loss occurred AND bandwidth stays well below 80 KB/s ceiling.
            long totalSimDrops = (host.ActiveTransport as NgoTransportAdapter)?.SimulatedPacketsDropped ?? 0L;
            for (int i = 0; i < 3; i++)
                totalSimDrops += (clients[i].ActiveTransport as NgoTransportAdapter)?.SimulatedPacketsDropped ?? 0L;
            Assert.GreaterOrEqual(totalSimDrops, 1L, "Bucket C 2% packet loss simulator must drop >= 1 packet across 4P stream.");

            BandwidthTelemetryReport hostBw = hostBroadcaster.GetBandwidthReport();
            Assert.IsTrue(hostBw.Meets80KbpsBudget, $"Host broadcast {hostBw.KilobytesPerSecond:F2} KB/s exceeded 80 KB/s.");
            Assert.Less(hostBw.KilobytesPerSecond, 25.0);

            for (int i = 0; i < 3; i++)
            {
                BandwidthTelemetryReport clientBw = clients[i].ActiveTransport.GetTelemetry();
                Assert.IsTrue(clientBw.Meets80KbpsBudget, $"Client P{clientSlots[i]} {clientBw.KilobytesPerSecond:F2} KB/s exceeded 80 KB/s.");
            }

            WriteBucketCTelemetryReceipt(hostBw.KilobytesPerSecond, totalSimDrops, clientSlots, clientReceivers);
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator BucketC_4P_LiveNgo_150msRtt_EscrowIdempotency_ZeroDoubleSpends()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7952);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCHighLatency.WithSeed(4040);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S024_BucketC_EscrowHost", registerSingleton: true);
            host.ConfigureHeartbeatSettings(0.25f, 12.0f);
            host.ConfigureNetworkSimulation(in sim);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < 3; i++)
            {
                CoopNetworkSimulationProfile cSim = sim.WithSeed(4100 + i);
                clients[i] = SpawnBootstrapInstance($"S024_BucketC_EscrowClient_{i + 2}", registerSingleton: false);
                clients[i].ConfigureHeartbeatSettings(0.25f, 12.0f);
                clients[i].ConfigureNetworkSimulation(in cSim);
                Assert.IsTrue(clients[i].StartCoopClient("127.0.0.1", port));
            }

            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == 4;
                for (int i = 0; i < 3; i++)
                {
                    if (clients[i].SessionState != CoopNetworkSessionState.ClientConnected)
                        ready = false;
                }
                if (ready) break;
                yield return null;
            }
            Assert.AreEqual(4, host.ConnectedClientCount);

            var escrow = new CoopEconomyEscrow(BalanceCatalog.CreateDefaultV2());
            for (int slot = 1; slot <= 4; slot++)
                escrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 500, isSoloMatch: false);

            var dedup = new CoopCommandDeduplicationFilter();
            byte[] bodyBuf = new byte[4];
            byte[] envBuf = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            byte[] rxBuf = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];

            CoopTransportFrameCodec.EncodeEscrowSpendBody(250, bodyBuf, out int bodyLen);

            // Each client sends legitimate spend, duplicate CommandId replay, AND a spoofed slot-1 command!
            for (int i = 0; i < 3; i++)
            {
                byte slot = (byte)Mathf.Clamp(clients[i].ActiveTransport.LocalPlayerSlot, 2, 4);
                long seq = 900L + slot;

                CoopTransportFrameCodec.EncodeCommandEnvelope(
                    CoopReliableCommandKind.EscrowSpend,
                    slot,
                    seq,
                    new ReadOnlySpan<byte>(bodyBuf, 0, bodyLen),
                    envBuf,
                    out int totalLen);

                var span = new ReadOnlySpan<byte>(envBuf, 0, totalLen);
                clients[i].ActiveTransport.SendReliableCommand(span);
                clients[i].ActiveTransport.SendReliableCommand(span); // Duplicate replay

                // Spoofed attempt claiming slot 1
                CoopTransportFrameCodec.EncodeCommandEnvelope(
                    CoopReliableCommandKind.EscrowSpend,
                    playerSlot: 1,
                    sequence: 999L + slot,
                    new ReadOnlySpan<byte>(bodyBuf, 0, bodyLen),
                    envBuf,
                    out int spoofLen);
                clients[i].ActiveTransport.SendReliableCommand(new ReadOnlySpan<byte>(envBuf, 0, spoofLen));
            }

            long dupesRejected = 0L;
            long spoofsRejected = 0L;
            for (int tick = 0; tick < 25; tick++)
            {
                for (int i = 0; i < 3; i++)
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);

                while (host.ActiveTransport.TryDequeueReliableCommand(rxBuf, out int bytesRead, out ulong senderClientId))
                {
                    var span = new ReadOnlySpan<byte>(rxBuf, 0, bytesRead);
                    if (!CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body))
                        continue;
                    if (hdr.Kind != CoopReliableCommandKind.EscrowSpend)
                        continue;

                    if (!host.ActiveTransport.TryGetAssignedSlot(senderClientId, out int authSlot) || authSlot != hdr.PlayerSlot)
                    {
                        spoofsRejected++;
                        continue;
                    }

                    var cmdId = new CommandId(authSlot, hdr.CommandSequence);
                    if (!dedup.TryAcceptCommand(cmdId))
                    {
                        dupesRejected++;
                        continue;
                    }

                    if (CoopTransportFrameCodec.TryDecodeEscrowSpendBody(body, out int amount))
                        escrow.SpendSignalPoints(cmdId, new MatchPlayerId(authSlot), amount);
                }

                yield return null;
            }

            Assert.AreEqual(500, escrow.GetPlayer(new MatchPlayerId(1)).SignalPoints, "Host SP must be immune to client slot spoofing.");
            for (int slot = 2; slot <= 4; slot++)
            {
                Assert.AreEqual(250, escrow.GetPlayer(new MatchPlayerId(slot)).SignalPoints,
                    $"Slot P{slot} must be deducted exactly once (500 -> 250 SP), zero double-spends.");
            }
            Assert.AreEqual(3L, dupesRejected, "All 3 duplicate CommandId replays must be rejected.");
            Assert.AreEqual(3L, spoofsRejected, "All 3 spoofed slot-1 commands must be rejected.");
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator BucketC_4P_LiveNgo_MidMatchClientDisconnect_DespawnsPuppetCleanlyWithZeroSoftlocks()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7953);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(5050);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S024_BucketC_DiscHost", registerSingleton: true);
            host.ConfigureHeartbeatSettings(0.25f, 12.0f);
            host.ConfigureNetworkSimulation(in sim);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < 3; i++)
            {
                CoopNetworkSimulationProfile cSim = sim.WithSeed(5100 + i);
                clients[i] = SpawnBootstrapInstance($"S024_BucketC_DiscClient_{i + 2}", registerSingleton: false);
                clients[i].ConfigureHeartbeatSettings(0.25f, 12.0f);
                clients[i].ConfigureNetworkSimulation(in cSim);
                Assert.IsTrue(clients[i].StartCoopClient("127.0.0.1", port));
            }

            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == 4;
                for (int i = 0; i < 3; i++)
                {
                    if (clients[i].SessionState != CoopNetworkSessionState.ClientConnected)
                        ready = false;
                }
                if (ready) break;
                yield return null;
            }
            Assert.AreEqual(4, host.ConnectedClientCount);

            int droppedSlot = clients[1].ActiveTransport.LocalPlayerSlot;
            Assert.GreaterOrEqual(droppedSlot, 2);

            var hostBroadcasterGo = new GameObject("BucketC_DiscBroadcaster");
            var hostReceiverGo = new GameObject("BucketC_DiscReceiver");
            var hostRemoteMgrGo = new GameObject("BucketC_DiscHostRemoteMgr");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(hostReceiverGo);
            _extraObjects.Add(hostRemoteMgrGo);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var hostReceiver = hostReceiverGo.AddComponent<CoopSnapshotReceiver>();
            var hostRemoteMgr = hostRemoteMgrGo.AddComponent<CoopRemotePlayerManager>();
            hostBroadcaster.Bind(host.ActiveTransport);
            hostRemoteMgr.Bind(hostReceiver, null, null, null, BalanceCatalog.CreateDefaultV2(), localPlayerSlot: 1);

            host.ActiveTransport.PeerDisconnected += evt =>
            {
                if (!evt.IsLocalClient && evt.AssignedSlot >= 2)
                    hostRemoteMgr.DespawnRemotePlayer(evt.AssignedSlot);
            };

            bool includeDroppedSlot = true;
            var noZombies = new List<ZombieReplicationState>(0);
            var players = new List<PlayerSnapshotState>(4);

            for (uint t = 1u; t <= 20u; t++)
            {
                players.Clear();
                for (int s = 1; s <= 4; s++)
                {
                    if (s == droppedSlot && !includeDroppedSlot)
                        continue;
                    players.Add(new PlayerSnapshotState((byte)s, s * 2f, 0f, 0f, 0f, 0f, 0, (byte)(s % 4), false));
                }

                hostBroadcaster.TickBroadcast(t, players, noZombies);
                if (!hostBroadcaster.LastEncodedFrame.IsEmpty)
                    hostReceiver.TryIngestRawSnapshot(hostBroadcaster.LastEncodedFrame, out _);

                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                for (int i = 0; i < 3; i++)
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                yield return null;
            }

            Assert.AreEqual(3, hostRemoteMgr.GetActivePresenterCount());
            Assert.IsTrue(hostRemoteMgr.TryGetPresenter(droppedSlot, out _));

            // Disconnect client cleanly mid-match
            includeDroppedSlot = false;
            clients[1].ShutdownSession();

            float discDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < discDeadline && hostRemoteMgr.TryGetPresenter(droppedSlot, out _))
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clients[0].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clients[2].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                yield return null;
            }

            Assert.IsFalse(hostRemoteMgr.TryGetPresenter(droppedSlot, out _),
                $"Disconnected slot P{droppedSlot} puppet must be cleanly despawned.");
            Assert.AreEqual(2, hostRemoteMgr.GetActivePresenterCount(),
                "Remaining 2 remote puppets must stay active without softlocks.");
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        private static void WriteBucketCTelemetryReceipt(
            double hostKbps,
            long totalSimulatedDrops,
            byte[] clientSlots,
            CoopSnapshotReceiver[] clientReceivers)
        {
            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), TelemetryOutputRelativePath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = string.Format(
                CultureInfo.InvariantCulture,
                "{{\n" +
                "  \"sprint\": \"S024\",\n" +
                "  \"testId\": \"S024-T04\",\n" +
                "  \"simRttMs\": 150,\n" +
                "  \"simJitterMs\": 15,\n" +
                "  \"simPacketLossPct\": 2.0,\n" +
                "  \"hostBandwidthKBps\": {0:F2},\n" +
                "  \"budgetCeilingKBps\": 80.0,\n" +
                "  \"simulatedPacketsDropped\": {1},\n" +
                "  \"clients\": [\n" +
                "    {{ \"slot\": {2}, \"acceptedSnapshots\": {3}, \"lastBytes\": {4} }},\n" +
                "    {{ \"slot\": {5}, \"acceptedSnapshots\": {6}, \"lastBytes\": {7} }},\n" +
                "    {{ \"slot\": {8}, \"acceptedSnapshots\": {9}, \"lastBytes\": {10} }}\n" +
                "  ]\n" +
                "}}\n",
                hostKbps,
                totalSimulatedDrops,
                clientSlots[0], clientReceivers[0].AcceptedSnapshotCount, clientReceivers[0].LastAcceptedBytes,
                clientSlots[1], clientReceivers[1].AcceptedSnapshotCount, clientReceivers[1].LastAcceptedBytes,
                clientSlots[2], clientReceivers[2].AcceptedSnapshotCount, clientReceivers[2].LastAcceptedBytes);

            File.WriteAllText(fullPath, json);
        }
    }
}
