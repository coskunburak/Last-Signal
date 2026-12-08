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
    public sealed class CoopLagCompMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            Scene isolated = SceneManager.CreateScene($"S023_LagComp_{++_sceneSeq}");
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

            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null && boot.gameObject != null)
                    UnityEngine.Object.Destroy(boot.gameObject);
            }
            _bootstraps.Clear();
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
            Assert.Fail("PlayMode NGO lag-comp tests require UNITY_EDITOR and LS_HAS_NGO.");
            return null;
#endif
        }

        private CoopZombieAgent SpawnHostZombie(int entityId, ZombieArchetype archetype, Vector3 position, float maxHp)
        {
            var go = new GameObject($"S023_PlayZombie_{entityId}");
            go.transform.position = position;
            _extraObjects.Add(go);

            var agent = go.AddComponent<CoopZombieAgent>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            agent.Initialize(
                entityId,
                archetype,
                maxHp,
                catalog.Zombies[archetype],
                match: null,
                barricade: null,
                targetPlayer: null,
                catalog: null);
            agent.enabled = false; // Deterministic transform control in isolated test scene (no NavMesh required).
            return agent;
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
        public IEnumerator LiveNgo_150msRtt_MovingRunnerHeadshot_ConfirmedWithHitConfirmPacketAndSpDelta()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7931;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S023_Host_150ms", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S023_Client_150ms", registerSingleton: false);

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

            ulong remoteClientId = client.ActiveTransport.LocalClientId;
            byte clientSlot = (byte)Mathf.Clamp(client.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            if (host.ActiveTransport is NgoTransportAdapter ngoHost)
                ngoHost.SetPeerRttOverrideMs(remoteClientId, 150f);

            var catalog = BalanceCatalog.CreateDefaultV2();
            var lagBuffer = new LagCompensationBuffer(16);
            uint serverTick = 100u;
            var hostAgents = new List<CoopZombieAgent>();
            CoopZombieAgent runner = SpawnHostZombie(301, ZombieArchetype.Runner, Vector3.zero, 200f);
            hostAgents.Add(runner);

            var validator = new CoopHostLagCompValidator(
                lagBuffer,
                catalog,
                matchController: null,
                agentLookup: id => id == 301 && runner != null ? runner : null,
                serverTickProvider: () => serverTick);

            var hostBridgeGo = new GameObject("S023_HostBridge_150ms");
            var clientBridgeGo = new GameObject("S023_ClientBridge_150ms");
            _extraObjects.Add(hostBridgeGo);
            _extraObjects.Add(clientBridgeGo);

            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var clientBridge = clientBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            hostBridge.Bind(host.ActiveTransport, validator);
            clientBridge.Bind(client.ActiveTransport, validator: null);

            HitConfirmPacket receivedConfirm = default;
            bool gotConfirm = false;
            clientBridge.HitConfirmReceived += pkt =>
            {
                receivedConfirm = pkt;
                gotConfirm = true;
            };

            // Record 11 ticks (100..110) with runner moving +0.40 m/tick along +X.
            // At tick 110, runner is at X = 4.00m. At 150ms RTT (4.5 ticks back = tick 105.5), head is at X = 2.20m.
            for (uint t = 100u; t <= 110u; t++)
            {
                serverTick = t;
                runner.transform.position = new Vector3((t - 100u) * 0.40f, 0f, 10f);
                validator.RecordHostTick(t, hostAgents);
            }

            bool sent = clientBridge.SubmitFireCommand(
                shotId: 501u,
                playerSlot: clientSlot,
                clientTick: 0,
                eyeOrigin: new Vector3(2.20f, 1.62f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_ar556_carbine"),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 95f);
            Assert.IsTrue(sent);

            byte[] rxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline && !gotConfirm)
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(host.ActiveTransport, hostBridge, rxScratch);
                PumpReliableCommands(client.ActiveTransport, clientBridge, rxScratch);
                yield return null;
            }

            Assert.IsTrue(gotConfirm, "Client must receive reliable HitConfirmPacket from Host over NGO.");
            Assert.IsTrue(receivedConfirm.Confirmed);
            Assert.AreEqual(501, receivedConfirm.ShotId);
            Assert.AreEqual(301, receivedConfirm.TargetEntityId);
            Assert.IsTrue(receivedConfirm.IsHeadshot);
            Assert.AreEqual(HitFeedbackTier.CriticalHead, receivedConfirm.HitTier);
            Assert.Greater(receivedConfirm.SignalPointsDelta, 0);
            Assert.Less(runner.CurrentHealth, runner.MaxHealth);
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator LiveNgo_350msRtt_ClampedStrictlyAt200msCap()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7932;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S023_Host_350ms", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S023_Client_350ms", registerSingleton: false);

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

            ulong remoteClientId = client.ActiveTransport.LocalClientId;
            byte clientSlot = (byte)Mathf.Clamp(client.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            if (host.ActiveTransport is NgoTransportAdapter ngoHost)
                ngoHost.SetPeerRttOverrideMs(remoteClientId, 350f);

            var catalog = BalanceCatalog.CreateDefaultV2();
            var lagBuffer = new LagCompensationBuffer(16);
            uint serverTick = 200u;
            var hostAgents = new List<CoopZombieAgent>();
            CoopZombieAgent runner = SpawnHostZombie(302, ZombieArchetype.Runner, Vector3.zero, 200f);
            hostAgents.Add(runner);

            var validator = new CoopHostLagCompValidator(
                lagBuffer,
                catalog,
                matchController: null,
                agentLookup: id => id == 302 && runner != null ? runner : null,
                serverTickProvider: () => serverTick);

            var hostBridgeGo = new GameObject("S023_HostBridge_350ms");
            var clientBridgeGo = new GameObject("S023_ClientBridge_350ms");
            _extraObjects.Add(hostBridgeGo);
            _extraObjects.Add(clientBridgeGo);

            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var clientBridge = clientBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            hostBridge.Bind(host.ActiveTransport, validator);
            clientBridge.Bind(client.ActiveTransport, validator: null);

            var receivedConfirms = new List<HitConfirmPacket>();
            clientBridge.HitConfirmReceived += pkt => receivedConfirms.Add(pkt);

            // Ticks 200..212, X = (t - 200) * 0.50m.
            // At tick 212: 350ms raw (~10.5 ticks back -> X=0.75m) MUST clamp to 200ms (6 ticks back = tick 206 -> X=3.00m).
            for (uint t = 200u; t <= 212u; t++)
            {
                serverTick = t;
                runner.transform.position = new Vector3((t - 200u) * 0.50f, 0f, 10f);
                validator.RecordHostTick(t, hostAgents);
            }

            // Shot 1: aimed at 350ms-old X = 0.75m -> MUST MISS because rewind is clamped to 200ms!
            clientBridge.SubmitFireCommand(
                shotId: 601u,
                playerSlot: clientSlot,
                clientTick: 0,
                eyeOrigin: new Vector3(0.75f, 1.62f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_ar556_carbine"),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 95f);

            // Shot 2: aimed at 200ms clamped position (tick 206 -> X = 3.00m) -> MUST HIT!
            clientBridge.SubmitFireCommand(
                shotId: 602u,
                playerSlot: clientSlot,
                clientTick: 0,
                eyeOrigin: new Vector3(3.00f, 1.62f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_ar556_carbine"),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 95f);

            byte[] rxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline && receivedConfirms.Count < 2)
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(host.ActiveTransport, hostBridge, rxScratch);
                PumpReliableCommands(client.ActiveTransport, clientBridge, rxScratch);
                yield return null;
            }

            Assert.AreEqual(2, receivedConfirms.Count);
            Assert.AreEqual(601, receivedConfirms[0].ShotId);
            Assert.IsFalse(receivedConfirms[0].Confirmed, "350ms position must miss under <=200ms hard rewind cap.");
            Assert.IsTrue(receivedConfirms[0].WasRewindClamped);

            Assert.AreEqual(602, receivedConfirms[1].ShotId);
            Assert.IsTrue(receivedConfirms[1].Confirmed, "200ms clamped position must confirm hit.");
            Assert.IsTrue(receivedConfirms[1].WasRewindClamped);
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator LiveNgo_150msRtt_LegSeverConvertsToCrawler_AndBroadcastsLimbSeverPacket()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7933;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S023_Host_Limb", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S023_Client_Limb", registerSingleton: false);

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

            ulong remoteClientId = client.ActiveTransport.LocalClientId;
            byte clientSlot = (byte)Mathf.Clamp(client.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            if (host.ActiveTransport is NgoTransportAdapter ngoHost)
                ngoHost.SetPeerRttOverrideMs(remoteClientId, 150f);

            var catalog = BalanceCatalog.CreateDefaultV2();
            var lagBuffer = new LagCompensationBuffer(16);
            uint serverTick = 310u;
            var hostAgents = new List<CoopZombieAgent>();
            CoopZombieAgent shambler = SpawnHostZombie(303, ZombieArchetype.Shambler, Vector3.zero, 120f);
            hostAgents.Add(shambler);

            var validator = new CoopHostLagCompValidator(
                lagBuffer,
                catalog,
                matchController: null,
                agentLookup: id => id == 303 && shambler != null ? shambler : null,
                serverTickProvider: () => serverTick);

            var hostBridgeGo = new GameObject("S023_HostBridge_Limb");
            var clientBridgeGo = new GameObject("S023_ClientBridge_Limb");
            _extraObjects.Add(hostBridgeGo);
            _extraObjects.Add(clientBridgeGo);

            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var clientBridge = clientBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            hostBridge.Bind(host.ActiveTransport, validator);
            clientBridge.Bind(client.ActiveTransport, validator: null);

            LimbSeverPacket receivedSever = default;
            HitConfirmPacket receivedConfirm = default;
            bool gotSever = false;
            bool gotConfirm = false;
            clientBridge.LimbSeverReceived += pkt =>
            {
                receivedSever = pkt;
                gotSever = true;
            };
            clientBridge.HitConfirmReceived += pkt =>
            {
                receivedConfirm = pkt;
                gotConfirm = true;
            };

            for (uint t = 300u; t <= 310u; t++)
            {
                serverTick = t;
                shambler.transform.position = new Vector3((t - 300u) * 0.20f, 0f, 9f);
                validator.RecordHostTick(t, hostAgents);
            }

            // 150ms RTT = 4.5 ticks back = tick 305.5 -> X = 5.5 * 0.20 = 1.10m. LeftLeg offset X = -0.17 -> 0.93m, Y = 0.29m.
            clientBridge.SubmitFireCommand(
                shotId: 701u,
                playerSlot: clientSlot,
                clientTick: 0,
                eyeOrigin: new Vector3(0.93f, 0.29f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_mk14_scout"),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 125f);

            byte[] rxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline && (!gotConfirm || !gotSever))
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(host.ActiveTransport, hostBridge, rxScratch);
                PumpReliableCommands(client.ActiveTransport, clientBridge, rxScratch);
                yield return null;
            }

            Assert.IsTrue(gotConfirm);
            Assert.IsTrue(gotSever, "Host must broadcast LimbSeverPacket to clients on leg sever.");
            Assert.IsTrue(shambler.IsCrawler);
            Assert.AreEqual(303, receivedSever.EntityId);
            Assert.IsTrue(receivedSever.ConvertedToCrawler);
            Assert.IsTrue(DismemberFlags.HasAnyLeg(receivedSever.NewDismemberMask));
            Assert.AreEqual(HitFeedbackTier.KillOrDismember, receivedConfirm.HitTier);
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator LiveNgo_DuplicateFireCommandAndAmmoMod_DeduplicatedAndAuthoritative()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7934;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S023_Host_DupMod", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S023_Client_DupMod", registerSingleton: false);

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

            byte clientSlot = (byte)Mathf.Clamp(client.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            var catalog = BalanceCatalog.CreateDefaultV2();
            var lagBuffer = new LagCompensationBuffer(16);
            uint serverTick = 405u;
            var hostAgents = new List<CoopZombieAgent>();
            CoopZombieAgent riot = SpawnHostZombie(304, ZombieArchetype.ArmoredRiot, new Vector3(0f, 0f, 10f), 400f);
            hostAgents.Add(riot);

            var ammoModGo = new GameObject("S023_HostAmmoMod");
            _extraObjects.Add(ammoModGo);
            var ammoMod = ammoModGo.AddComponent<CoopAmmoModProcessor>();
            ammoMod.SetForceNextProcForTest(true);

            var validator = new CoopHostLagCompValidator(
                lagBuffer,
                catalog,
                matchController: null,
                agentLookup: id => id == 304 && riot != null ? riot : null,
                serverTickProvider: () => serverTick,
                ammoModProcessor: ammoMod);

            validator.RecordHostTick(serverTick, hostAgents);

            var hostBridgeGo = new GameObject("S023_HostBridge_DupMod");
            var clientBridgeGo = new GameObject("S023_ClientBridge_DupMod");
            _extraObjects.Add(hostBridgeGo);
            _extraObjects.Add(clientBridgeGo);

            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var clientBridge = clientBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            hostBridge.Bind(host.ActiveTransport, validator);
            clientBridge.Bind(client.ActiveTransport, validator: null);

            int confirmCount = 0;
            clientBridge.HitConfirmReceived += _ => confirmCount++;

            // Submit the same ShotId=801, Seq=801 twice: Host must execute once and reject duplicate!
            var cmd = new FireCommandPacket(
                shotId: 801,
                playerSlot: clientSlot,
                clientTick: 405,
                origin: new Vec3(0f, 1.0f, 0f),
                direction: new Vec3(0f, 0f, 1f),
                weaponIndex: CoopWeaponIndexMap.ToByte(new WeaponId("wpn_ar556_carbine")),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.ArmorShred,
                flags: 0,
                maxRangeMeters: 95f);

            clientBridge.SubmitFireCommand(in cmd, commandSequence: 801L);
            clientBridge.SubmitFireCommand(in cmd, commandSequence: 801L);

            byte[] rxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline &&
                   (hostBridge.DuplicateFireCommandsRejected < 1L || confirmCount < 1))
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(host.ActiveTransport, hostBridge, rxScratch);
                PumpReliableCommands(client.ActiveTransport, clientBridge, rxScratch);
                yield return null;
            }

            Assert.AreEqual(1L, hostBridge.FireCommandsValidatedOnHost);
            Assert.AreEqual(1L, hostBridge.DuplicateFireCommandsRejected);
            Assert.AreEqual(1, confirmCount);
            Assert.AreEqual(1, ammoMod.ArmorShredProcCount, "ArmorShred AmmoMod must execute once on Host.");
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }
    }
}
