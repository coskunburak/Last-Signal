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
    [TestFixture]
    public sealed class CoopPlayerPredictionPlayModeTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            Scene isolated = SceneManager.CreateScene($"S022_Prediction_{++_sceneSeq}");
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
                if (boot != null)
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
            Assert.IsNotNull(prefab, $"Missing prefab at {BootstrapPrefabPath}.");

            bool prevActive = prefab.activeSelf;
            GameObject instance;
            prefab.SetActive(false);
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
            Assert.Fail("PlayMode NGO prediction tests require UNITY_EDITOR and LS_HAS_NGO.");
            return null;
#endif
        }

        [UnityTest]
        public IEnumerator LiveNgo_HostAndClient_Redundant3FrameInputToHostAuthority_And531BReconciliation()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7925;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S022_Host_NGO", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S022_Client_NGO", registerSingleton: false);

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

            var hostAuthority = new CoopHostMovementAuthority();
            hostAuthority.RegisterSlot(1, new Vec3(0f, 0f, 0f));
            hostAuthority.RegisterSlot(clientSlot, new Vec3(0f, 0f, 0f));

            var broadcasterGo = new GameObject("S022_Broadcaster_NGO");
            var receiverGo = new GameObject("S022_Receiver_NGO");
            var clientPlayerGo = new GameObject("S022_ClientPlayer_NGO");
            var visualCamRootGo = new GameObject("VisualCameraRoot");
            visualCamRootGo.transform.SetParent(clientPlayerGo.transform, false);
            visualCamRootGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);

            _extraObjects.Add(broadcasterGo);
            _extraObjects.Add(receiverGo);
            _extraObjects.Add(clientPlayerGo);

            var broadcaster = broadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var receiver = receiverGo.AddComponent<CoopSnapshotReceiver>();
            var pred = clientPlayerGo.AddComponent<CoopPlayerPredictionController>();

            pred.SetSimulationEnvironmentOptions(useCharacterControllerMove: false, floorHeightY: 0f, enforceFloorClamp: true);
            pred.Configure(null, null, visualCamRootGo.transform, client.ActiveTransport, clientSlot);
            pred.BindSnapshotReceiver(receiver);
            receiver.Bind(client.ActiveTransport);
            broadcaster.Bind(host.ActiveTransport);

            byte[] inputRxScratch = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];

            broadcaster.SetExternalStateCollector((playersOut, zombiesOut) =>
            {
                playersOut.Add(new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false));
                if (hostAuthority.TryGetAuthoritativeState(clientSlot, out CoopPredictedState authClient, out uint ackTick))
                {
                    playersOut.Add(new PlayerSnapshotState(
                        clientSlot,
                        authClient.Position.X,
                        authClient.Position.Y,
                        authClient.Position.Z,
                        authClient.YawDeg,
                        authClient.PitchDeg,
                        authClient.IsSprinting ? (byte)1 : (byte)0,
                        0,
                        false,
                        (byte)(ackTick & 0xFFu),
                        ackTick > 0u));
                }
                for (byte p = 2; p <= 4; p++)
                {
                    if (p != clientSlot)
                        playersOut.Add(new PlayerSnapshotState(p, p * 2f, 0f, -2f, 0f, 0f, 0, 0, false));
                }

                for (int z = 0; z < 40; z++)
                {
                    zombiesOut.Add(new ZombieReplicationState(
                        z + 1,
                        ZombieArchetype.Shambler,
                        (z % 10) * 2f,
                        0f,
                        10f + z * 0.4f,
                        180f,
                        ZombieAnimState.Walk,
                        0,
                        255));
                }
            });

            var clock = new CoopSimulationTickClock(CoopSnapshotCodec.FixedTickRateHz);
            uint nextInputTick = 1u;
            for (int frame = 0; frame < 45; frame++)
            {
                clock.BeginFrame(CoopSnapshotCodec.FixedTickStepSeconds);
                while (clock.TryConsumeTick(out uint serverTick))
                {
                    var input = new CoopMovementInputFrame(
                        nextInputTick++,
                        moveX: (serverTick % 20u < 10u) ? 0.5f : -0.5f,
                        moveZ: 1.0f,
                        yawDeg: (serverTick * 4f) % 360f,
                        pitchDeg: -5f,
                        flags: CoopMovementInputFlags.Sprint);
                    pred.RecordAndPredict(in input);
                    pred.SendRedundantInputsIfReady();

                    client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);

                    while (host.ActiveTransport.TryDequeueRawInput(inputRxScratch, out int bytesRead, out ulong _))
                    {
                        hostAuthority.ProcessRedundantInputPacket(
                            clientSlot,
                            new ReadOnlySpan<byte>(inputRxScratch, 0, bytesRead),
                            out _);
                    }

                    broadcaster.TickBroadcast(serverTick);
                    receiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                }

                yield return null;
            }

            for (int drain = 0; drain < 10; drain++)
            {
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                while (host.ActiveTransport.TryDequeueRawInput(inputRxScratch, out int bytesRead, out ulong _))
                {
                    hostAuthority.ProcessRedundantInputPacket(
                        clientSlot,
                        new ReadOnlySpan<byte>(inputRxScratch, 0, bytesRead),
                        out _);
                }
                broadcaster.TickBroadcast(100u + (uint)drain);
                receiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            var hostNgo = host.ActiveTransport as NgoTransportAdapter;
            var clientNgo = client.ActiveTransport as NgoTransportAdapter;
            Assert.IsNotNull(hostNgo);
            Assert.IsNotNull(clientNgo);

            Assert.GreaterOrEqual(clientNgo.TotalInputPacketsSent, 30L);
            Assert.GreaterOrEqual(hostNgo.TotalInputPacketsReceived, 20L);
            Assert.Greater(hostAuthority.GetLastProcessedInputTick(clientSlot), 20u);
            Assert.GreaterOrEqual(receiver.AcceptedSnapshotCount, 20L);
            Assert.AreEqual(531, receiver.LastAcceptedBytes);
            Assert.IsTrue(pred.Engine.HasReconciled, "Client prediction controller must reconcile against Host AckInputTick.");
            Assert.AreEqual(0L, pred.Engine.HardSnapCount, "Legal NGO kiting must produce zero hard snaps.");
            Assert.Less(pred.Engine.LastObservedErrorMeters, CoopPredictionConstants.IgnoreThresholdMeters,
                "Client and Host authoritative positions must converge within < 0.08m.");
            Assert.IsTrue(broadcaster.GetBandwidthReport().Meets80KbpsBudget);
            Assert.IsTrue(pred.InputBandwidthMeter.Meets80KbpsBudget);
#else
            Assert.Inconclusive("LS_HAS_NGO is not active in this scripting define configuration.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator Simulated150msRtt_2PercentLoss_CharacterControllerKiting_SmoothVisualCameraRoot()
        {
            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floorGo.name = "S022_PlayMode_ArenaFloor";
            floorGo.transform.position = Vector3.zero;
            floorGo.transform.localScale = new Vector3(12f, 1f, 12f);
            _extraObjects.Add(floorGo);

            var playerGo = new GameObject("S022_PlayMode_KitingPlayer");
            playerGo.transform.position = new Vector3(0f, 1.0f, 0f);
            _extraObjects.Add(playerGo);

            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = Vector3.zero;

            var visualCamRootGo = new GameObject("VisualCameraRoot");
            visualCamRootGo.transform.SetParent(playerGo.transform, false);
            visualCamRootGo.transform.localPosition = Vector3.zero;

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(visualCamRootGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            var cam = camGo.AddComponent<Camera>();

            var playerCtrl = playerGo.AddComponent<CoopPlayerController>();
            playerCtrl.ConfigureReferences(cam, null, null);
            playerCtrl.ConfigureVisualCameraRoot(visualCamRootGo.transform);

            var pred = playerGo.AddComponent<CoopPlayerPredictionController>();
            pred.SetSimulationEnvironmentOptions(useCharacterControllerMove: true, floorHeightY: 0.9f, enforceFloorClamp: false);
            playerCtrl.ConfigurePredictionController(pred);

            var transport = new LocalLoopbackTransportAdapter(
                rttMs: 150f,
                jitterMs: 12f,
                packetLossRate: 0.02f,
                simulatedConnectedPlayers: 2);
            transport.StartHost();

            pred.BindTransport(transport, localPlayerSlot: 2);
            pred.SetPredictionTestOverrides(forcePredictionMode: true, allowHostLoopbackSend: true);

            var authority = new CoopHostMovementAuthority();
            authority.RegisterSlot(2, new Vec3(0f, 1.0f, 0f), 0f, floorHeightY: 0.9f);

            byte[] rxBuf = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            float maxHorizontalDisplacement = 0f;
            for (uint tick = 1u; tick <= 90u; tick++)
            {
                var input = new CoopMovementInputFrame(
                    tick,
                    moveX: (tick % 30u < 15u) ? 0.7f : -0.7f,
                    moveZ: 1.0f,
                    yawDeg: (tick * 3f) % 360f,
                    pitchDeg: -5f,
                    flags: CoopMovementInputFlags.Sprint);

                pred.RecordAndPredict(in input);
                int bytes = pred.SendRedundantInputsIfReady();
                Assert.Greater(bytes, 0);
                Assert.LessOrEqual(bytes, CoopMovementInputPacketCodec.MaxPacketBytes);

                transport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                while (transport.TryDequeueRawInput(rxBuf, out int readLen, out _))
                {
                    authority.ProcessRedundantInputPacket(2, new ReadOnlySpan<byte>(rxBuf, 0, readLen), out _);
                }

                // Trigger a mild 0.35m drift correction at tick 45 to exercise smooth visual root convergence.
                if (tick == 45u && pred.Engine.History.TryGetState(40u, out CoopPredictedState st40))
                {
                    pred.ReconcileWithHost(40u, new Vector3(st40.Position.X + 0.35f, st40.Position.Y, st40.Position.Z));
                    Assert.AreEqual(CoopReconciliationAction.ReplayAndSmooth, pred.LastReconciliationResult.Action);
                }

                pred.UpdateVisualSmoothing(CoopSnapshotCodec.FixedTickStepSeconds);
                float horizDist = new Vector2(playerGo.transform.position.x, playerGo.transform.position.z).magnitude;
                if (horizDist > maxHorizontalDisplacement)
                    maxHorizontalDisplacement = horizDist;
                yield return null;
            }

            // Drain remaining packets
            for (int d = 0; d < 12; d++)
            {
                transport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                while (transport.TryDequeueRawInput(rxBuf, out int readLen, out _))
                    authority.ProcessRedundantInputPacket(2, new ReadOnlySpan<byte>(rxBuf, 0, readLen), out _);
                pred.UpdateVisualSmoothing(CoopSnapshotCodec.FixedTickStepSeconds);
                float horizDist = new Vector2(playerGo.transform.position.x, playerGo.transform.position.z).magnitude;
                if (horizDist > maxHorizontalDisplacement)
                    maxHorizontalDisplacement = horizDist;
                yield return null;
            }

            Assert.AreEqual(90u, authority.GetLastProcessedInputTick(2),
                "All 90 kiting ticks must reach Host despite 150ms RTT + 2% packet loss.");
            Assert.AreEqual(0L, pred.Engine.HardSnapCount);
            Assert.IsFalse(pred.Engine.VisualSmoothing.IsSmoothingActive,
                "0.08s visual camera root smoothing must finish converging within a few frames.");
            Assert.AreEqual(Vector3.zero.x, visualCamRootGo.transform.localPosition.x, 0.002f);
            Assert.AreEqual(Vector3.zero.z, visualCamRootGo.transform.localPosition.z, 0.002f);
            float finalHorizDist = new Vector2(playerGo.transform.position.x, playerGo.transform.position.z).magnitude;
            Assert.Greater(maxHorizontalDisplacement, 4.0f, "Player physics root must kite across the arena.");
            Assert.Greater(finalHorizDist, 1.0f, "Player physics root must advance significantly from origin during kiting.");
            transport.Disconnect();
        }

        [UnityTest]
        public IEnumerator SoloLoopback_Parity_PredictionControllerStaysIdleWithoutInterferingWithLocalMovement()
        {
            var bootGo = new GameObject("S022_SoloBootstrap");
            _extraObjects.Add(bootGo);
            var bootstrap = bootGo.AddComponent<CoopNetworkBootstrap>();
            Assert.IsTrue(bootstrap.StartSoloLoopback());
            Assert.AreEqual(CoopNetworkSessionState.SoloLoopback, bootstrap.SessionState);

            var playerGo = new GameObject("S022_SoloPlayer");
            _extraObjects.Add(playerGo);
            var pred = playerGo.AddComponent<CoopPlayerPredictionController>();
            pred.BindTransport(bootstrap.ActiveTransport, localPlayerSlot: 1);

            Assert.IsFalse(pred.IsRemoteClientPredictionActive,
                "Solo Loopback Host must NOT enter remote-client prediction mode.");
            Assert.AreEqual(0, pred.SendRedundantInputsIfReady());

            yield return null;
            bootstrap.ShutdownSession();
            Assert.AreEqual(CoopNetworkSessionState.Idle, bootstrap.SessionState);
        }
    }
}
