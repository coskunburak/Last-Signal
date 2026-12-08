using System;
using System.Collections;
using System.Collections.Generic;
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
    [TestFixture]
    public sealed class CoopRemotePlayerSyncMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();
        private readonly List<ICoopNetworkTransport> _extraTransports = new List<ICoopNetworkTransport>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopGoreSettings.ResetForTests();

            Scene isolated = SceneManager.CreateScene($"S024_RemotePlayer_{++_sceneSeq}");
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

            for (int i = _extraTransports.Count - 1; i >= 0; i--)
            {
                _extraTransports[i]?.Disconnect();
            }
            _extraTransports.Clear();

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
            Assert.Fail("PlayMode NGO remote player tests require UNITY_EDITOR and LS_HAS_NGO.");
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

        private static void PumpReliableCommands(ICoopNetworkTransport transport, CoopWeaponNetworkBridge bridge, byte[] rxScratch)
        {
            while (transport.TryDequeueReliableCommand(rxScratch, out int bytesRead, out ulong senderClientId))
            {
                var span = new ReadOnlySpan<byte>(rxScratch, 0, bytesRead);
                if (CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body))
                    bridge.HandleInboundReliableCommand(senderClientId, in hdr, body);
            }
        }

        private static List<ZombieReplicationState> BuildTestZombiePack(int count)
        {
            var list = new List<ZombieReplicationState>(count);
            for (int i = 0; i < count; i++)
            {
                list.Add(new ZombieReplicationState(
                    entityId: 100 + i,
                    archetype: (ZombieArchetype)(i % 6),
                    posX: (i % 10) * 2.5f - 10f,
                    posY: 0f,
                    posZ: 12f + (i / 10) * 3f,
                    yawDeg: (i * 23f) % 360f,
                    animState: ZombieAnimState.Run,
                    dismemberMask: 0,
                    healthRatioByte: 255));
            }
            return list;
        }

        [UnityTest]
        public IEnumerator PlayMode_RemotePlayerManager_SpawnsAndInterpolates3RemotePuppetsUnder150msRttAnd2PctLoss()
        {
            var transport = new LocalLoopbackTransportAdapter(
                rttMs: 150f,
                jitterMs: 12f,
                packetLossRate: 0.02f,
                simulatedConnectedPlayers: 4);
            transport.StartHost();
            _extraTransports.Add(transport);

            var broadcasterGo = new GameObject("S024_Broadcaster");
            var receiverGo = new GameObject("S024_Receiver");
            var managerGo = new GameObject("S024_RemotePlayerManager");
            _extraObjects.Add(broadcasterGo);
            _extraObjects.Add(receiverGo);
            _extraObjects.Add(managerGo);

            var broadcaster = broadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var receiver = receiverGo.AddComponent<CoopSnapshotReceiver>();
            var manager = managerGo.AddComponent<CoopRemotePlayerManager>();

            broadcaster.Bind(transport);
            receiver.Bind(transport);
            manager.Bind(receiver, weaponBridge: null, themeCatalog: null, vfxPoolManager: null, BalanceCatalog.CreateDefaultV2(), localPlayerSlot: 1);

            var players = new List<PlayerSnapshotState>(4);
            List<ZombieReplicationState> zombies = BuildTestZombiePack(CoopSnapshotCodec.MaxZombies);

            for (uint t = 1u; t <= 60u; t++)
            {
                players.Clear();
                players.Add(new PlayerSnapshotState(
                    slot: 1,
                    posX: 0f,
                    posY: 0f,
                    posZ: 0f,
                    yawDeg: 0f,
                    pitchDeg: 0f,
                    stance: (byte)PlayerSnapshotStance.Standing,
                    activeWeaponSlot: 0,
                    isDowned: false,
                    ackInputTickLow: (byte)(t & 0xFFu),
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier0,
                    flags: PlayerSnapshotFlags.None));

                players.Add(new PlayerSnapshotState(
                    slot: 2,
                    posX: t * 0.25f,
                    posY: 0f,
                    posZ: 2f,
                    yawDeg: (340f + t * 2f) % 360f,
                    pitchDeg: -15f,
                    stance: (byte)PlayerSnapshotStance.Sprinting,
                    activeWeaponSlot: 1,
                    isDowned: false,
                    ackInputTickLow: (byte)(t & 0xFFu),
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier1,
                    flags: PlayerSnapshotFlags.Flashlight));

                players.Add(new PlayerSnapshotState(
                    slot: 3,
                    posX: -4f,
                    posY: 0f,
                    posZ: t * 0.15f,
                    yawDeg: 180f,
                    pitchDeg: 20f,
                    stance: (byte)PlayerSnapshotStance.Crouching,
                    activeWeaponSlot: 4,
                    isDowned: false,
                    ackInputTickLow: (byte)(t & 0xFFu),
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier2,
                    flags: PlayerSnapshotFlags.Ads | PlayerSnapshotFlags.Bleeding));

                players.Add(new PlayerSnapshotState(
                    slot: 4,
                    posX: -6f,
                    posY: 0f,
                    posZ: 4f,
                    yawDeg: 90f,
                    pitchDeg: 0f,
                    stance: (byte)PlayerSnapshotStance.Standing,
                    activeWeaponSlot: 6,
                    isDowned: false,
                    ackInputTickLow: (byte)(t & 0xFFu),
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier3,
                    flags: PlayerSnapshotFlags.Reloading | PlayerSnapshotFlags.Flashlight));

                broadcaster.TickBroadcast(t, players, zombies);
                transport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                receiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
            }

            for (int drain = 0; drain < 12; drain++)
            {
                transport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                receiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
            }

            yield return null;

            Assert.Greater(receiver.AcceptedSnapshotCount, 40L);
            Assert.AreEqual(3, manager.GetActivePresenterCount(), "Local slot 1 must be skipped; slots 2, 3, 4 must spawn.");
            Assert.IsFalse(manager.TryGetPresenter(1, out _));
            Assert.IsTrue(manager.TryGetPresenter(2, out CoopRemotePlayerPresenter p2));
            Assert.IsTrue(manager.TryGetPresenter(3, out CoopRemotePlayerPresenter p3));
            Assert.IsTrue(manager.TryGetPresenter(4, out CoopRemotePlayerPresenter p4));

            double renderTime = manager.LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble;
            manager.ForceInterpolateAll(renderTime);

            Assert.IsTrue(p2.HasInterpolatedState);
            Assert.Greater(p2.transform.position.x, 5.0f);
            Assert.AreEqual(1, p2.ActiveWeaponIndex);
            Assert.AreEqual(OverclockTier.Tier1, p2.ActiveOverclockTier);
            Assert.IsTrue(p2.IsFlashlightActive);
            Assert.AreEqual(-15f, p2.CurrentAppliedPitchDeg, 1.0f);

            Assert.IsTrue(p3.HasInterpolatedState);
            Assert.Greater(p3.transform.position.z, 3.0f);
            Assert.AreEqual(4, p3.ActiveWeaponIndex);
            Assert.AreEqual(OverclockTier.Tier2, p3.ActiveOverclockTier);
            Assert.IsTrue(p3.CurrentState.IsCrouching);
            Assert.IsTrue(p3.CurrentState.IsAiming);
            Assert.IsTrue(p3.CurrentState.IsBleeding);
            Assert.IsFalse(p3.IsFlashlightActive);
            Assert.AreEqual(20f, p3.CurrentAppliedPitchDeg, 1.0f);

            Assert.IsTrue(p4.HasInterpolatedState);
            Assert.AreEqual(6, p4.ActiveWeaponIndex);
            Assert.AreEqual(OverclockTier.Tier3, p4.ActiveOverclockTier);
            Assert.IsTrue(p4.CurrentState.IsReloading);
            Assert.IsTrue(p4.IsFlashlightActive);

            BandwidthTelemetryReport bw = broadcaster.GetBandwidthReport();
            Assert.IsTrue(bw.Meets80KbpsBudget, $"4P+40Z snapshot bandwidth {bw.KilobytesPerSecond:F2} KB/s exceeded 80 KB/s.");
            Assert.LessOrEqual(bw.KilobytesPerSecond, 80.0);
        }

        [UnityTest]
        public IEnumerator PlayMode_RemoteFiringVfx_BroadcastsMuzzleFlashAcrossClients()
        {
            var hostTransport = new LocalLoopbackTransportAdapter(0f, 0f, 0f, simulatedConnectedPlayers: 2);
            hostTransport.StartHost();
            var clientTransport = new LocalLoopbackTransportAdapter(0f, 0f, 0f, simulatedConnectedPlayers: 2);
            clientTransport.StartClient("127.0.0.1");
            _extraTransports.Add(hostTransport);
            _extraTransports.Add(clientTransport);

            var vfxGo = new GameObject("S024_ClientVfxPool");
            var hostBridgeGo = new GameObject("S024_HostBridge");
            var clientBridgeGo = new GameObject("S024_ClientBridge");
            var receiverGo = new GameObject("S024_ClientReceiver");
            var managerGo = new GameObject("S024_ClientRemoteMgr");
            _extraObjects.Add(vfxGo);
            _extraObjects.Add(hostBridgeGo);
            _extraObjects.Add(clientBridgeGo);
            _extraObjects.Add(receiverGo);
            _extraObjects.Add(managerGo);

            var vfxPool = vfxGo.AddComponent<CoopVfxPoolManager>();
            vfxPool.Initialize(null);

            var validator = new CoopHostLagCompValidator(new LagCompensationBuffer(4), BalanceCatalog.CreateDefaultV2());
            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var clientBridge = clientBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var receiver = receiverGo.AddComponent<CoopSnapshotReceiver>();
            var manager = managerGo.AddComponent<CoopRemotePlayerManager>();

            hostBridge.Bind(hostTransport, validator);
            clientBridge.Bind(clientTransport, validator: null);
            manager.Bind(receiver, clientBridge, themeCatalog: null, vfxPoolManager: vfxPool, BalanceCatalog.CreateDefaultV2(), localPlayerSlot: 2);

            // Seed client receiver with ticks 10..11 so remote shooter puppet (slot 3) exists and is interpolated.
            byte[] snapBuf = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var snapPlayers = new List<PlayerSnapshotState>(2)
            {
                new PlayerSnapshotState(2, 0f, 0f, 0f, 0f, 0f, (byte)PlayerSnapshotStance.Standing, 0, false),
                new PlayerSnapshotState(3, 4f, 0f, 0f, 0f, 0f, (byte)PlayerSnapshotStance.Standing, 4, false, 0, false, OverclockTier.Tier2, PlayerSnapshotFlags.Ads)
            };
            var noZombies = new List<ZombieReplicationState>(0);

            CoopSnapshotCodec.EncodeSnapshotWithHealth(10, snapPlayers, noZombies, snapBuf, out int len10);
            Assert.AreEqual(CoopSnapshotDecodeStatus.Accepted, receiver.TryIngestRawSnapshot(new ReadOnlySpan<byte>(snapBuf, 0, len10), out _));
            CoopSnapshotCodec.EncodeSnapshotWithHealth(11, snapPlayers, noZombies, snapBuf, out int len11);
            Assert.AreEqual(CoopSnapshotDecodeStatus.Accepted, receiver.TryIngestRawSnapshot(new ReadOnlySpan<byte>(snapBuf, 0, len11), out _));

            Assert.IsTrue(manager.TryGetPresenter(3, out CoopRemotePlayerPresenter shooterPuppet));
            manager.ForceInterpolateAll(11u * CoopSnapshotCodec.FixedTickStepSecondsDouble);

            // 1) Host broadcasts a shot VFX for slot 3 -> Client receives and fires 3P muzzle flash + VFX pool tracer.
            hostBridge.BroadcastHostShotVfx(
                shotId: 501u,
                hostSlot: 3,
                tick: 11,
                origin: new Vector3(4f, 1.5f, 0f),
                direction: Vector3.forward,
                weaponId: new WeaponId("wpn_ar556_carbine"),
                overclockTier: OverclockTier.Tier2,
                ammoMod: AmmoModType.None,
                isAiming: true,
                maxRangeMeters: 95f);

            byte[] rxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            CoopTransportCommandHeader capturedBroadcastHdr = default;
            byte[] capturedBroadcastBody = new byte[CoopTransportFrameCodec.FireCommandBodyBytes];
            int capturedBodyLen = 0;

            while (hostTransport.TryDequeueReliableCommand(rxScratch, out int bytesRead, out ulong senderId))
            {
                var span = new ReadOnlySpan<byte>(rxScratch, 0, bytesRead);
                Assert.IsTrue(CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body));
                if ((hdr.Flags & CoopWeaponNetworkBridge.FlagServerBroadcast) != 0)
                {
                    capturedBroadcastHdr = hdr;
                    capturedBodyLen = body.Length;
                    body.CopyTo(capturedBroadcastBody);
                }
                clientBridge.HandleInboundReliableCommand(senderId, in hdr, body);
            }

            Assert.Greater(capturedBodyLen, 0);
            Assert.AreEqual(1L, clientBridge.RemoteFireBroadcastsReceived);
            Assert.AreEqual(1L, shooterPuppet.MuzzleFlashCount);
            Assert.AreEqual(new WeaponId("wpn_ar556_carbine"), shooterPuppet.LastMuzzleFlashWeaponId);
            Assert.AreEqual(OverclockTier.Tier2, shooterPuppet.LastMuzzleFlashOverclockTier);
            Assert.IsTrue(shooterPuppet.IsMuzzleFlashBurstActive);
            Assert.GreaterOrEqual(vfxPool.ActiveMuzzleTracers, 1);

            // 2) Anti-spoof: unauthorized non-host client (senderClientId = 99UL) injecting FlagServerBroadcast must be rejected!
            clientBridge.HandleInboundReliableCommand(
                senderClientId: 99UL,
                in capturedBroadcastHdr,
                new ReadOnlySpan<byte>(capturedBroadcastBody, 0, capturedBodyLen));

            Assert.AreEqual(1L, clientBridge.SpoofedCommandsRejected);
            Assert.AreEqual(1L, shooterPuppet.MuzzleFlashCount, "Spoofed non-host fire broadcast must NOT trigger muzzle flash.");

            // 3) Authoritative FireCommand on Host -> Host broadcasts FlagServerBroadcast -> Client observes second muzzle flash.
            var fireCmd = new FireCommandPacket(
                shotId: 502,
                playerSlot: 3,
                clientTick: 11,
                origin: new Vec3(4f, 1.5f, 0f),
                direction: new Vec3(0f, 0f, 1f),
                weaponIndex: CoopWeaponIndexMap.ToByte(new WeaponId("wpn_mk14_scout")),
                overclockTier: OverclockTier.Tier3,
                ammoMod: AmmoModType.None,
                flags: FireCommandPacket.FlagAiming,
                maxRangeMeters: 125f);

            byte[] fireBodyBuf = new byte[CoopTransportFrameCodec.FireCommandBodyBytes];
            byte[] fireEnvBuf = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            CoopTransportFrameCodec.EncodeFireCommandBody(in fireCmd, fireBodyBuf, out int fireBodyBytes);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.Fire,
                playerSlot: 3,
                sequence: 502L,
                new ReadOnlySpan<byte>(fireBodyBuf, 0, fireBodyBytes),
                fireEnvBuf,
                out int fireEnvBytes);

            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeCommandEnvelope(
                new ReadOnlySpan<byte>(fireEnvBuf, 0, fireEnvBytes),
                out CoopTransportCommandHeader fireHdr,
                out ReadOnlySpan<byte> fireBody));
            hostBridge.HandleInboundReliableCommand(0UL, in fireHdr, fireBody);

            while (hostTransport.TryDequeueReliableCommand(rxScratch, out int bytesRead, out ulong senderId))
            {
                var span = new ReadOnlySpan<byte>(rxScratch, 0, bytesRead);
                if (CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body) &&
                    hdr.Kind == CoopReliableCommandKind.Fire &&
                    (hdr.Flags & CoopWeaponNetworkBridge.FlagServerBroadcast) != 0)
                {
                    clientBridge.HandleInboundReliableCommand(senderId, in hdr, body);
                }
            }

            Assert.AreEqual(1L, hostBridge.FireCommandsValidatedOnHost);
            Assert.AreEqual(2L, hostBridge.RemoteFireBroadcastsSent);
            Assert.AreEqual(2L, shooterPuppet.MuzzleFlashCount);
            Assert.AreEqual(new WeaponId("wpn_mk14_scout"), shooterPuppet.LastMuzzleFlashWeaponId);
            Assert.AreEqual(OverclockTier.Tier3, shooterPuppet.LastMuzzleFlashOverclockTier);

            yield return null;
        }

        [UnityTest]
        public IEnumerator PlayMode_RemotePlayerDisconnectAndUnload_CleansUpPuppetsWithZeroLeaks()
        {
            var clientTransport = new LocalLoopbackTransportAdapter(0f, 0f, 0f, simulatedConnectedPlayers: 4);
            clientTransport.StartClient("127.0.0.1");
            _extraTransports.Add(clientTransport);

            var receiverGo = new GameObject("S024_LeakTestReceiver");
            var bridgeGo = new GameObject("S024_LeakTestBridge");
            var managerGo = new GameObject("S024_LeakTestManager");
            _extraObjects.Add(receiverGo);
            _extraObjects.Add(bridgeGo);
            _extraObjects.Add(managerGo);

            var receiver = receiverGo.AddComponent<CoopSnapshotReceiver>();
            var bridge = bridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var manager = managerGo.AddComponent<CoopRemotePlayerManager>();

            bridge.Bind(clientTransport, validator: null);
            manager.Bind(receiver, bridge, themeCatalog: null, vfxPoolManager: null, BalanceCatalog.CreateDefaultV2(), localPlayerSlot: 1);

            byte[] snapBuf = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var players = new List<PlayerSnapshotState>(4)
            {
                new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false),
                new PlayerSnapshotState(2, 2f, 0f, 0f, 0f, 0f, 0, 1, false),
                new PlayerSnapshotState(3, 4f, 0f, 0f, 0f, 0f, 0, 2, false),
                new PlayerSnapshotState(4, 6f, 0f, 0f, 0f, 0f, 0, 3, false)
            };
            var noZombies = new List<ZombieReplicationState>(0);

            CoopSnapshotCodec.EncodeSnapshotWithHealth(1, players, noZombies, snapBuf, out int len1);
            Assert.AreEqual(CoopSnapshotDecodeStatus.Accepted, receiver.TryIngestRawSnapshot(new ReadOnlySpan<byte>(snapBuf, 0, len1), out _));

            Assert.AreEqual(3, manager.GetActivePresenterCount());
            Assert.IsNotNull(GameObject.Find("RemotePlayer_P2"));
            Assert.IsNotNull(GameObject.Find("RemotePlayer_P3"));
            Assert.IsNotNull(GameObject.Find("RemotePlayer_P4"));

            // Disconnect single player slot 3
            manager.DespawnRemotePlayer(3);
            yield return null;

            Assert.AreEqual(2, manager.GetActivePresenterCount());
            Assert.IsFalse(manager.TryGetPresenter(3, out _));
            Assert.IsNull(GameObject.Find("RemotePlayer_P3"));

            // Unload / full teardown
            manager.DespawnAll();
            manager.Unbind();
            yield return null;

            Assert.AreEqual(0, manager.GetActivePresenterCount());
            Assert.IsNull(GameObject.Find("RemotePlayer_P2"));
            Assert.IsNull(GameObject.Find("RemotePlayer_P4"));
            Assert.IsNull(manager.BoundSnapshotReceiver);
            Assert.IsNull(manager.BoundWeaponBridge);
            Assert.IsFalse(manager.HasServerTimeAnchor);

            // Subsequent snapshot & broadcast events after Unbind must NOT respawn puppets or throw
            CoopSnapshotCodec.EncodeSnapshotWithHealth(2, players, noZombies, snapBuf, out int len2);
            Assert.AreEqual(CoopSnapshotDecodeStatus.Accepted, receiver.TryIngestRawSnapshot(new ReadOnlySpan<byte>(snapBuf, 0, len2), out _));

            var strayShot = new FireCommandPacket(1, 2, 2, new Vec3(2f, 1.4f, 0f), new Vec3(0f, 0f, 1f));
            byte[] fireBodyBuf = new byte[CoopTransportFrameCodec.FireCommandBodyBytes];
            byte[] fireEnvBuf = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            CoopTransportFrameCodec.EncodeFireCommandBody(in strayShot, fireBodyBuf, out int fireBodyBytes);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.Fire,
                2,
                1L,
                new ReadOnlySpan<byte>(fireBodyBuf, 0, fireBodyBytes),
                fireEnvBuf,
                out int fireEnvBytes,
                flags: CoopWeaponNetworkBridge.FlagServerBroadcast);
            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeCommandEnvelope(
                new ReadOnlySpan<byte>(fireEnvBuf, 0, fireEnvBytes),
                out CoopTransportCommandHeader strayHdr,
                out ReadOnlySpan<byte> strayBody));
            bridge.HandleInboundReliableCommand(0UL, in strayHdr, strayBody);

            Assert.AreEqual(0, manager.GetActivePresenterCount());
        }

        [UnityTest]
        public IEnumerator PlayMode_NgoHostAndClient_ReplicatesRemotePlayer3PPuppetAndMuzzleFlash()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7941);
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S024_Host_NGO", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S024_Client_NGO", registerSingleton: false);

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float connectDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < connectDeadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || host.ConnectedClientCount < 2))
            {
                yield return null;
            }

            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, client.SessionState);
            Assert.GreaterOrEqual(host.ConnectedClientCount, 2);

            byte clientSlot = (byte)Mathf.Clamp(client.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            Assert.AreNotEqual(1, clientSlot, "Client must receive a remote slot != 1.");

            var catalog = BalanceCatalog.CreateDefaultV2();
            var hostAuthority = new CoopHostMovementAuthority();
            hostAuthority.RegisterSlot(1, new Vec3(0f, 0f, 0f));
            hostAuthority.RegisterSlot(clientSlot, new Vec3(3f, 0f, 0f));

            var hostBroadcasterGo = new GameObject("S024_NgoHostBroadcaster");
            var hostReceiverGo = new GameObject("S024_NgoHostReceiver");
            var hostBridgeGo = new GameObject("S024_NgoHostBridge");
            var hostRemoteMgrGo = new GameObject("S024_NgoHostRemoteMgr");
            var hostVfxGo = new GameObject("S024_NgoHostVfx");

            var clientPlayerGo = new GameObject("S024_NgoClientPlayer");
            var visualCamRootGo = new GameObject("VisualCameraRoot");
            visualCamRootGo.transform.SetParent(clientPlayerGo.transform, false);
            visualCamRootGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            var clientReceiverGo = new GameObject("S024_NgoClientReceiver");
            var clientBridgeGo = new GameObject("S024_NgoClientBridge");
            var clientRemoteMgrGo = new GameObject("S024_NgoClientRemoteMgr");
            var clientVfxGo = new GameObject("S024_NgoClientVfx");

            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(hostReceiverGo);
            _extraObjects.Add(hostBridgeGo);
            _extraObjects.Add(hostRemoteMgrGo);
            _extraObjects.Add(hostVfxGo);
            _extraObjects.Add(clientPlayerGo);
            _extraObjects.Add(clientReceiverGo);
            _extraObjects.Add(clientBridgeGo);
            _extraObjects.Add(clientRemoteMgrGo);
            _extraObjects.Add(clientVfxGo);

            var hostVfxPool = hostVfxGo.AddComponent<CoopVfxPoolManager>();
            hostVfxPool.Initialize(null);
            var clientVfxPool = clientVfxGo.AddComponent<CoopVfxPoolManager>();
            clientVfxPool.Initialize(null);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var hostReceiver = hostReceiverGo.AddComponent<CoopSnapshotReceiver>();
            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var hostRemoteMgr = hostRemoteMgrGo.AddComponent<CoopRemotePlayerManager>();
            var hostValidator = new CoopHostLagCompValidator(new LagCompensationBuffer(4), catalog);

            hostBroadcaster.Bind(host.ActiveTransport);
            hostBridge.Bind(host.ActiveTransport, hostValidator);
            hostRemoteMgr.Bind(hostReceiver, hostBridge, null, hostVfxPool, catalog, localPlayerSlot: 1);

            var clientPred = clientPlayerGo.AddComponent<CoopPlayerPredictionController>();
            var clientReceiver = clientReceiverGo.AddComponent<CoopSnapshotReceiver>();
            var clientBridge = clientBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var clientRemoteMgr = clientRemoteMgrGo.AddComponent<CoopRemotePlayerManager>();

            clientPred.SetSimulationEnvironmentOptions(useCharacterControllerMove: false, floorHeightY: 0f, enforceFloorClamp: true);
            clientPred.Configure(null, null, visualCamRootGo.transform, client.ActiveTransport, clientSlot);
            clientReceiver.Bind(client.ActiveTransport);
            clientPred.BindSnapshotReceiver(clientReceiver);
            clientBridge.Bind(client.ActiveTransport, validator: null);
            clientRemoteMgr.Bind(clientReceiver, clientBridge, null, clientVfxPool, catalog, localPlayerSlot: clientSlot);

            uint currentServerTick = 0u;
            hostBroadcaster.SetExternalStateCollector((playersOut, zombiesOut) =>
            {
                playersOut.Add(new PlayerSnapshotState(
                    slot: 1,
                    posX: currentServerTick * 0.12f,
                    posY: 0f,
                    posZ: -1.5f,
                    yawDeg: (345f + currentServerTick * 2f) % 360f,
                    pitchDeg: 12f,
                    stance: (byte)PlayerSnapshotStance.Standing,
                    activeWeaponSlot: 1,
                    isDowned: false,
                    ackInputTickLow: (byte)(currentServerTick & 0xFFu),
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier1,
                    flags: PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Ads));

                if (hostAuthority.TryGetRemoteHostState(clientSlot, out CoopRemotePlayerHostState remoteState))
                {
                    playersOut.Add(new PlayerSnapshotState(
                        remoteState.Slot,
                        remoteState.Position.X,
                        remoteState.Position.Y,
                        remoteState.Position.Z,
                        remoteState.YawDeg,
                        remoteState.PitchDeg,
                        (byte)remoteState.Stance,
                        remoteState.WeaponIndex,
                        (remoteState.Flags & PlayerSnapshotFlags.Downed) != 0,
                        (byte)(remoteState.LastProcessedInputTick & 0xFFu),
                        remoteState.LastProcessedInputTick > 0u,
                        remoteState.OverclockTier,
                        remoteState.Flags));
                }
            });

            byte[] inputRxScratch = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            byte presentationMeta = CoopMovementInputFrame.PackPresentationMeta(
                weaponIndex: 4,
                overclockTier: OverclockTier.Tier2,
                isFlashlightOn: true,
                isReloading: false,
                isCrouching: true);

            for (uint t = 1u; t <= 30u; t++)
            {
                currentServerTick = t;
                var inputFrame = new CoopMovementInputFrame(
                    tick: t,
                    moveX: 0f,
                    moveZ: 1.0f,
                    yawDeg: 20f,
                    pitchDeg: -22f,
                    flags: CoopMovementInputFlags.Aiming,
                    deltaTime: CoopSnapshotCodec.FixedTickStepSeconds,
                    presentationMeta: presentationMeta);

                clientPred.RecordAndPredict(in inputFrame);
                clientPred.SendRedundantInputsIfReady();

                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);

                while (host.ActiveTransport.TryDequeueRawInput(inputRxScratch, out int bytesRead, out ulong _))
                {
                    hostAuthority.ProcessRedundantInputPacket(
                        clientSlot,
                        new ReadOnlySpan<byte>(inputRxScratch, 0, bytesRead),
                        out _);
                }

                hostBroadcaster.TickBroadcast(t);
                if (!hostBroadcaster.LastEncodedFrame.IsEmpty)
                    hostReceiver.TryIngestRawSnapshot(hostBroadcaster.LastEncodedFrame, out _);

                clientReceiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            for (int drain = 0; drain < 12; drain++)
            {
                currentServerTick++;
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                while (host.ActiveTransport.TryDequeueRawInput(inputRxScratch, out int bytesRead, out ulong _))
                {
                    hostAuthority.ProcessRedundantInputPacket(
                        clientSlot,
                        new ReadOnlySpan<byte>(inputRxScratch, 0, bytesRead),
                        out _);
                }
                hostBroadcaster.TickBroadcast(currentServerTick);
                if (!hostBroadcaster.LastEncodedFrame.IsEmpty)
                    hostReceiver.TryIngestRawSnapshot(hostBroadcaster.LastEncodedFrame, out _);
                clientReceiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            Assert.IsTrue(clientRemoteMgr.TryGetPresenter(1, out CoopRemotePlayerPresenter hostPuppetOnClient), "Client must spawn 3P puppet for Host slot 1.");
            Assert.IsTrue(hostRemoteMgr.TryGetPresenter(clientSlot, out CoopRemotePlayerPresenter clientPuppetOnHost), "Host must spawn 3P puppet for Client slot.");

            clientRemoteMgr.ForceInterpolateAll(clientRemoteMgr.LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble);
            hostRemoteMgr.ForceInterpolateAll(hostRemoteMgr.LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble);

            Assert.IsTrue(hostPuppetOnClient.HasInterpolatedState);
            Assert.AreEqual(1, hostPuppetOnClient.ActiveWeaponIndex);
            Assert.AreEqual(OverclockTier.Tier1, hostPuppetOnClient.ActiveOverclockTier);
            Assert.IsTrue(hostPuppetOnClient.IsFlashlightActive);
            Assert.IsTrue(hostPuppetOnClient.CurrentState.IsAiming);
            Assert.AreEqual(12f, hostPuppetOnClient.CurrentAppliedPitchDeg, 1.5f);

            Assert.IsTrue(clientPuppetOnHost.HasInterpolatedState);
            Assert.AreEqual(4, clientPuppetOnHost.ActiveWeaponIndex);
            Assert.AreEqual(OverclockTier.Tier2, clientPuppetOnHost.ActiveOverclockTier);
            Assert.IsTrue(clientPuppetOnHost.IsFlashlightActive);
            Assert.IsTrue(clientPuppetOnHost.CurrentState.IsCrouching);
            Assert.IsTrue(clientPuppetOnHost.CurrentState.IsAiming);
            Assert.AreEqual(-22f, clientPuppetOnHost.CurrentAppliedPitchDeg, 1.5f);

            // Replicate remote firing VFX in both directions over live NGO reliable command channel
            Assert.IsTrue(clientBridge.SubmitFireCommand(
                shotId: 901u,
                playerSlot: clientSlot,
                clientTick: 30,
                eyeOrigin: new Vector3(3f, 1.5f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_ar556_carbine"),
                overclockTier: OverclockTier.Tier2,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 95f));

            hostBridge.BroadcastHostShotVfx(
                shotId: 902u,
                hostSlot: 1,
                tick: 30,
                origin: new Vector3(1f, 1.5f, -1.5f),
                direction: Vector3.forward,
                weaponId: new WeaponId("wpn_357_revolver"),
                overclockTier: OverclockTier.Tier1,
                ammoMod: AmmoModType.None,
                isAiming: true,
                maxRangeMeters: 75f);

            byte[] cmdRxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline &&
                   (clientPuppetOnHost.MuzzleFlashCount < 1L || hostPuppetOnClient.MuzzleFlashCount < 1L))
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(host.ActiveTransport, hostBridge, cmdRxScratch);
                PumpReliableCommands(client.ActiveTransport, clientBridge, cmdRxScratch);
                yield return null;
            }

            Assert.GreaterOrEqual(clientPuppetOnHost.MuzzleFlashCount, 1L, "Host 3P puppet for Client must play muzzle flash.");
            Assert.AreEqual(new WeaponId("wpn_ar556_carbine"), clientPuppetOnHost.LastMuzzleFlashWeaponId);
            Assert.AreEqual(OverclockTier.Tier2, clientPuppetOnHost.LastMuzzleFlashOverclockTier);

            Assert.GreaterOrEqual(hostPuppetOnClient.MuzzleFlashCount, 1L, "Client 3P puppet for Host must play muzzle flash.");
            Assert.AreEqual(new WeaponId("wpn_357_revolver"), hostPuppetOnClient.LastMuzzleFlashWeaponId);
            Assert.AreEqual(OverclockTier.Tier1, hostPuppetOnClient.LastMuzzleFlashOverclockTier);
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }
    }
}
