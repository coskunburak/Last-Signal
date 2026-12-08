using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
#endif

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopG2CertificationEditModeTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";

        private readonly List<GameObject> _createdGameObjects = new List<GameObject>();
        private readonly List<string> _tempDirectories = new List<string>();
        private readonly List<CoopNetworkBootstrap> _createdBootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<LocalLoopbackTransportAdapter> _createdLoopbacks = new List<LocalLoopbackTransportAdapter>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _createdBootstraps.Count; i++)
            {
                if (_createdBootstraps[i] != null)
                    _createdBootstraps[i].ShutdownSession();
            }
            _createdBootstraps.Clear();

            for (int i = 0; i < _createdLoopbacks.Count; i++)
                _createdLoopbacks[i]?.Disconnect();
            _createdLoopbacks.Clear();

            for (int i = 0; i < _createdGameObjects.Count; i++)
            {
                if (_createdGameObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdGameObjects[i]);
            }
            _createdGameObjects.Clear();

            for (int i = 0; i < _tempDirectories.Count; i++)
            {
                if (!string.IsNullOrEmpty(_tempDirectories[i]) && Directory.Exists(_tempDirectories[i]))
                    Directory.Delete(_tempDirectories[i], recursive: true);
            }
            _tempDirectories.Clear();
        }

        [Test]
        public void BandwidthAuditor_LocalLoopback30HzSampling_TracksBytesWithin80KbpsAndWritesJsonProof()
        {
            var loopback = new LocalLoopbackTransportAdapter(
                rttMs: 130f,
                jitterMs: 12f,
                packetLossRate: 0.02f,
                simulatedConnectedPlayers: 4);
            _createdLoopbacks.Add(loopback);
            loopback.StartHost();

            var go = TrackGameObject(new GameObject("S030_EditMode_BandwidthAuditor"));
            var broadcaster = go.AddComponent<CoopSnapshotBroadcaster>();
            var auditor = go.AddComponent<CoopNetworkBandwidthAuditor>();

            broadcaster.Bind(loopback);
            auditor.BindSinglePeer(loopback, broadcaster, receiver: null, localSlot: 1);

            var players = BuildSyntheticPlayers(4);
            var zombies = BuildSyntheticZombies(40);

            for (int tick = 1; tick <= 60; tick++)
            {
                int sentBytes = broadcaster.TickBroadcast((uint)tick, players, zombies);
                Assert.AreEqual(531, sentBytes);
                loopback.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds);
            }

            Assert.IsTrue(auditor.IsSamplingActive);
            Assert.IsTrue(auditor.Meets80KbpsBudget);

            CoopNetworkBandwidthSnapshot snap = auditor.CaptureSnapshot();
            Assert.AreEqual(531, snap.MaxSnapshotPayloadBytes);
            Assert.Greater(snap.HostTotalBytesSent, 0L);
            Assert.LessOrEqual(snap.HostAverageKilobytesPerSecond, 80.0);
            Assert.LessOrEqual(snap.HostPeakRollingKilobytesPerSecond, 80.0);
            Assert.IsTrue(snap.Meets80KbpsBudget);

            string tempDir = CreateTempDirectory();
            string proofPath = Path.Combine(tempDir, "s030_loopback_proof.json");
            bool written = auditor.WriteProofReceiptJson(proofPath, 130f, 12f, 0.02f, 4, "S030");
            Assert.IsTrue(written);
            Assert.IsTrue(File.Exists(proofPath));

            string json = File.ReadAllText(proofPath);
            StringAssert.Contains("\"sprint\": \"S030\"", json);
            StringAssert.Contains("\"playersConnected\": 4", json);
            StringAssert.Contains("\"maxSnapshotPayloadBytes\": 531", json);
            StringAssert.Contains("\"meets80KbpsBudget\": true", json);
        }

        [Test]
        public void BandwidthAuditor_NullAndDisableCleanup_IsSafeAndZeroException()
        {
            var go = TrackGameObject(new GameObject("S030_EditMode_BandwidthAuditor_NullSafe"));
            var auditor = go.AddComponent<CoopNetworkBandwidthAuditor>();

            Assert.DoesNotThrow(() => auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds));
            Assert.IsFalse(auditor.IsSamplingActive);
            Assert.AreEqual(0.0, auditor.CaptureSnapshot().ElapsedSeconds);

            Assert.DoesNotThrow(() => auditor.BindSinglePeer(null, null, null, 1));
            Assert.IsFalse(auditor.IsSamplingActive);

            var loopback = new LocalLoopbackTransportAdapter(0f, 0f, 0f, 1);
            _createdLoopbacks.Add(loopback);
            loopback.StartHost();
            auditor.BindSinglePeer(loopback, null, null, 1);
            Assert.IsTrue(auditor.IsSamplingActive);

            Assert.DoesNotThrow(() => auditor.SampleStep(float.NaN));
            Assert.DoesNotThrow(() => auditor.SampleStep(float.PositiveInfinity));
            Assert.DoesNotThrow(() => auditor.SampleStep(-1f));
            Assert.AreEqual(0.0, auditor.CaptureSnapshot().ElapsedSeconds);

            auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds);
            Assert.Greater(auditor.CaptureSnapshot().ElapsedSeconds, 0.0);

            auditor.ResetMetrics();
            Assert.AreEqual(0.0, auditor.CaptureSnapshot().ElapsedSeconds);
            Assert.AreEqual(0.0, auditor.LastSampleHostKBps);
            Assert.AreEqual(0.0, auditor.LastSamplePeakClientKBps);

            auditor.Unbind();
            Assert.IsFalse(auditor.IsSamplingActive);

            Assert.DoesNotThrow(() => UnityEngine.Object.DestroyImmediate(go));
        }

        [Test]
        public void MppmSessionBootstrapper_S030TelemetryHudAndExport_WorksWithoutExceptions()
        {
            var go = TrackGameObject(new GameObject("S030_EditMode_MppmBootstrapper"));
            var bootstrap = go.AddComponent<CoopNetworkBootstrap>();
            _createdBootstraps.Add(bootstrap);
            var auditor = go.AddComponent<CoopNetworkBandwidthAuditor>();
            var bootstrapper = go.AddComponent<CoopMppmSessionBootstrapper>();

            Assert.IsTrue(bootstrap.StartSoloLoopback());
            auditor.BindSinglePeer(bootstrap.ActiveTransport, null, null, 1);
            auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds);

            Assert.IsFalse(bootstrapper.IsTelemetryHudVisible);
            Assert.DoesNotThrow(() => bootstrapper.ToggleTelemetryHud());
            Assert.IsTrue(bootstrapper.IsTelemetryHudVisible);
            Assert.DoesNotThrow(() => bootstrapper.ToggleTelemetryHud());
            Assert.IsFalse(bootstrapper.IsTelemetryHudVisible);

            string tempDir = CreateTempDirectory();
            string proofPath = Path.Combine(tempDir, "s030_mppm_live_proof.json");
            bool exported = bootstrapper.ExportLiveBandwidthProof(proofPath);
            Assert.IsTrue(exported);
            Assert.IsTrue(File.Exists(proofPath));

            string json = File.ReadAllText(proofPath);
            StringAssert.Contains("\"sprint\": \"S030-LiveMPPM\"", json);
            StringAssert.Contains("\"meets80KbpsBudget\"", json);
        }

        [Test]
        public void NetworkPrefabs_GateG2Integrity_BootstrapAndPlayerPrefabHaveRequiredComponents()
        {
#if LS_HAS_NGO
            GameObject bootstrapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(bootstrapPrefab, $"Missing bootstrap prefab at {BootstrapPrefabPath}.");
            Assert.AreEqual(0, CountMissingScriptsRecursive(bootstrapPrefab),
                "PF_CoopNetworkBootstrap.prefab must have zero missing scripts.");

            var bootstrap = bootstrapPrefab.GetComponent<CoopNetworkBootstrap>();
            var networkManager = bootstrapPrefab.GetComponent<NetworkManager>();
            var unityTransport = bootstrapPrefab.GetComponent<UnityTransport>();

            Assert.IsNotNull(bootstrap, "CoopNetworkBootstrap missing on PF_CoopNetworkBootstrap.");
            Assert.IsNotNull(networkManager, "NetworkManager missing on PF_CoopNetworkBootstrap.");
            Assert.IsNotNull(unityTransport, "UnityTransport missing on PF_CoopNetworkBootstrap.");

            GameObject playerPrefab = networkManager.NetworkConfig.PlayerPrefab;
            Assert.IsNotNull(playerPrefab, "NetworkManager.NetworkConfig.PlayerPrefab must be assigned.");
            Assert.AreEqual(0, CountMissingScriptsRecursive(playerPrefab),
                "PlayerPrefab must have zero missing scripts.");

            Assert.IsNotNull(playerPrefab.GetComponent<CoopEconomyNetworkAdapter>(),
                "PlayerPrefab missing CoopEconomyNetworkAdapter.");
            Assert.IsNotNull(playerPrefab.GetComponent<CoopStationNetworkState>(),
                "PlayerPrefab missing CoopStationNetworkState.");
            Assert.IsNotNull(playerPrefab.GetComponent<CoopReviveNetworkController>(),
                "PlayerPrefab missing CoopReviveNetworkController.");
            Assert.IsNotNull(playerPrefab.GetComponent<CoopSessionResilienceController>(),
                "PlayerPrefab missing CoopSessionResilienceController.");
#else
            Assert.Fail("LS_HAS_NGO compiler define must be active for Gate G2 NGO prefab integrity checks.");
#endif
        }

        private GameObject TrackGameObject(GameObject go)
        {
            _createdGameObjects.Add(go);
            return go;
        }

        private string CreateTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "ls_cz_s030_ed_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            _tempDirectories.Add(path);
            return path;
        }

        private static int CountMissingScriptsRecursive(GameObject root)
        {
            int count = 0;
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
                count += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(transforms[i].gameObject);
            return count;
        }

        private static List<PlayerSnapshotState> BuildSyntheticPlayers(int count)
        {
            var players = new List<PlayerSnapshotState>(count);
            for (int i = 1; i <= count; i++)
            {
                players.Add(new PlayerSnapshotState(
                    slot: (byte)i,
                    posX: i * 2.5f,
                    posY: 0.25f,
                    posZ: -i * 1.5f,
                    yawDeg: (i * 45f) % 360f,
                    pitchDeg: -4f,
                    stance: (byte)(i % 4),
                    activeWeaponSlot: (byte)(i % 3),
                    isDowned: i == 4));
            }
            return players;
        }

        private static List<ZombieReplicationState> BuildSyntheticZombies(int count)
        {
            var zombies = new List<ZombieReplicationState>(count);
            for (int i = 1; i <= count; i++)
            {
                zombies.Add(new ZombieReplicationState(
                    entityId: i,
                    archetype: (ZombieArchetype)(i % 6),
                    posX: (i - 20) * 1.5f,
                    posY: 0f,
                    posZ: (i % 8) * 2.25f,
                    yawDeg: (i * 17f) % 360f,
                    animState: ZombieAnimState.Run,
                    dismemberMask: (byte)(i % 16),
                    healthRatioByte: (byte)(150 + (i % 100))));
            }
            return zombies;
        }
    }
}
