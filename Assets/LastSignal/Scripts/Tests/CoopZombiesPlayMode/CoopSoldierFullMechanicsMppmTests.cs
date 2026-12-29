using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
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
    /// Live 2-Client (Host + Client) Unity NGO 2.x + UnityTransport UDP integration tests verifying:
    /// - Full Human Soldier 3P posture, 8-way locomotion, stance, weapon swap, extended params, and Dual-Rig shadow parity
    /// - Bidirectional reliable SoldierAction RPC delivery (Fire, Reload, Melee, ThrowGrenade, Roll, Jump, HitReact, Misc, Social, Death, Revive)
    /// - Zero duplicate RPC executions and zero Animator parameter warnings.
    /// </summary>
    [TestFixture]
    public sealed class CoopSoldierFullMechanicsMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();
#if UNITY_EDITOR && LS_HAS_NGO
        private SessionPeers _peers;
#endif

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopGoreSettings.ResetForTests();

            Scene isolated = SceneManager.CreateScene($"S036_SoldierMppm_{++_sceneSeq}");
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

        [UnityTest]
        public IEnumerator HostAndClient_Replicate8WayLocomotion_Stances_WeaponSwap_And_OwnershipVisibilityParity()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            _peers = default;
            yield return StartTwoPlayerNgoSession(7961);
            SessionPeers peers = _peers;

            // Verify ownership & Dual-Rig shadow casting parity across Host and Client worlds
            Assert.That(peers.HostLocal.IsLocalOwner, Is.True);
            Assert.That(peers.ClientOnHost.IsLocalOwner, Is.False);
            Assert.That(peers.ClientLocal.IsLocalOwner, Is.True);
            Assert.That(peers.HostOnClient.IsLocalOwner, Is.False);

            Assert.That(peers.HostLocal.SpawnedBodyInstance, Is.Not.Null);
            Assert.That(peers.HostOnClient.SpawnedBodyInstance, Is.Not.Null);
            Assert.That(peers.ClientLocal.SpawnedBodyInstance, Is.Not.Null);
            Assert.That(peers.ClientOnHost.SpawnedBodyInstance, Is.Not.Null);

            AssertBodyShadowMode(peers.HostLocal, ShadowCastingMode.ShadowsOnly);
            AssertBodyShadowMode(peers.ClientOnHost, ShadowCastingMode.On);
            AssertBodyShadowMode(peers.ClientLocal, ShadowCastingMode.ShadowsOnly);
            AssertBodyShadowMode(peers.HostOnClient, ShadowCastingMode.On);

            // Drive Host owner: diagonal FL/FR movement, -25 deg pitch, Prone, M870 Pump shotgun
            peers.HostLocal.EquipWorldWeapon(new WeaponId("wpn_m870_pump"));
            peers.HostLocal.SetExtendedAnimatorState(
                SoldierWeaponType.Rifle,
                verticalVelocity: 0f,
                turnAngleDeg: -38f,
                isRolling: false,
                isWounded: false,
                isRelaxedIdle: false,
                isDead: false,
                isReviving: false);

            // Drive Client owner: diagonal BL/FL movement, +18 deg pitch, Crouching + AimingAds + Wounded, Arc Disruptor
            peers.ClientLocal.EquipWorldWeapon(new WeaponId("wpn_arc_disruptor"));
            peers.ClientLocal.SetExtendedAnimatorState(
                SoldierWeaponType.AssaultRifle,
                verticalVelocity: -1.5f,
                turnAngleDeg: 45f,
                isRolling: false,
                isWounded: true,
                isRelaxedIdle: false,
                isDead: false,
                isReviving: false);

            for (int f = 0; f < 40; f++)
            {
                peers.HostLocal.StepLocalPosture(
                    new Vector3(2.2f, 0f, 2.2f),
                    7.5f,
                    -25f,
                    ThirdPersonStanceFlags.Prone,
                    1f / 30f);

                peers.ClientLocal.StepLocalPosture(
                    new Vector3(-1.8f, 0f, 1.8f),
                    7.5f,
                    18f,
                    ThirdPersonStanceFlags.Crouching | ThirdPersonStanceFlags.AimingAds,
                    1f / 30f);

                yield return null;
            }

            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline)
            {
                peers.HostLocal.StepLocalPosture(new Vector3(2.2f, 0f, 2.2f), 7.5f, -25f, ThirdPersonStanceFlags.Prone, 1f / 30f);
                peers.ClientLocal.StepLocalPosture(new Vector3(-1.8f, 0f, 1.8f), 7.5f, 18f, ThirdPersonStanceFlags.Crouching | ThirdPersonStanceFlags.AimingAds, 1f / 30f);

                bool hostSyncedOnClient =
                    peers.HostOnClient.BodyAnimator.GetBool(CoopPlayerAnimatorParams.IsProne) &&
                    peers.HostOnClient.BodyAnimator.GetInteger(CoopPlayerAnimatorParams.WeaponType) == (int)SoldierWeaponType.Rifle &&
                    peers.HostOnClient.ActiveWeaponId == new WeaponId("wpn_m870_pump") &&
                    peers.HostOnClient.BodyAnimator.GetFloat("MoveX") > 0.15f &&
                    peers.HostOnClient.BodyAnimator.GetFloat("MoveY") > 0.15f;

                bool clientSyncedOnHost =
                    peers.ClientOnHost.BodyAnimator.GetBool(CoopPlayerAnimatorParams.IsCrouching) &&
                    peers.ClientOnHost.BodyAnimator.GetBool(CoopPlayerAnimatorParams.IsAiming) &&
                    peers.ClientOnHost.BodyAnimator.GetBool(CoopPlayerAnimatorParams.IsWounded) &&
                    peers.ClientOnHost.BodyAnimator.GetInteger(CoopPlayerAnimatorParams.WeaponType) == (int)SoldierWeaponType.AssaultRifle &&
                    peers.ClientOnHost.ActiveWeaponId == new WeaponId("wpn_arc_disruptor") &&
                    peers.ClientOnHost.BodyAnimator.GetFloat("MoveX") < -0.10f &&
                    peers.ClientOnHost.BodyAnimator.GetFloat("MoveY") > 0.10f;

                if (hostSyncedOnClient && clientSyncedOnHost)
                    break;

                yield return null;
            }

            // Assert Host replica on Client
            Assert.That(peers.HostOnClient.BodyAnimator.GetBool(CoopPlayerAnimatorParams.IsProne), Is.True);
            Assert.That(peers.HostOnClient.BodyAnimator.GetInteger(CoopPlayerAnimatorParams.WeaponType), Is.EqualTo((int)SoldierWeaponType.Rifle));
            Assert.That(peers.HostOnClient.ActiveWeaponId, Is.EqualTo(new WeaponId("wpn_m870_pump")));
            Assert.That(peers.HostOnClient.BodyAnimator.GetFloat("MoveX"), Is.GreaterThan(0.15f));
            Assert.That(peers.HostOnClient.BodyAnimator.GetFloat("MoveY"), Is.GreaterThan(0.15f));
            Assert.That(peers.HostOnClient.BodyAnimator.GetFloat(CoopPlayerAnimatorParams.TurnAngle), Is.EqualTo(-38f).Within(1.5f));
            Assert.That(peers.HostOnClient.BodyAnimator.GetFloat("AimPitch"), Is.LessThan(-0.1f));

            // Assert Client replica on Host
            Assert.That(peers.ClientOnHost.BodyAnimator.GetBool(CoopPlayerAnimatorParams.IsCrouching), Is.True);
            Assert.That(peers.ClientOnHost.BodyAnimator.GetBool(CoopPlayerAnimatorParams.IsAiming), Is.True);
            Assert.That(peers.ClientOnHost.BodyAnimator.GetBool(CoopPlayerAnimatorParams.IsWounded), Is.True);
            Assert.That(peers.ClientOnHost.BodyAnimator.GetInteger(CoopPlayerAnimatorParams.WeaponType), Is.EqualTo((int)SoldierWeaponType.AssaultRifle));
            Assert.That(peers.ClientOnHost.ActiveWeaponId, Is.EqualTo(new WeaponId("wpn_arc_disruptor")));
            Assert.That(peers.ClientOnHost.BodyAnimator.GetFloat("MoveX"), Is.LessThan(-0.10f));
            Assert.That(peers.ClientOnHost.BodyAnimator.GetFloat("MoveY"), Is.GreaterThan(0.10f));
            Assert.That(peers.ClientOnHost.BodyAnimator.GetFloat(CoopPlayerAnimatorParams.TurnAngle), Is.EqualTo(45f).Within(1.5f));
            Assert.That(peers.ClientOnHost.BodyAnimator.GetFloat("AimPitch"), Is.GreaterThan(0.1f));
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator HostAndClient_ReplicateAllSoldierActionRpcs_Bidirectionally_WithZeroDuplicationAndZeroWarnings()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            _peers = default;
            yield return StartTwoPlayerNgoSession(7962);
            SessionPeers peers = _peers;

            // Warm 1 frame
            yield return null;

            // Host triggers 11 distinct actions -> must replicate 1:1 to HostOnClient
            peers.HostLocal.TriggerFire(2);
            peers.HostLocal.TriggerReload();
            peers.HostLocal.TriggerMelee(3);
            peers.HostLocal.TriggerThrowGrenade(1);
            peers.HostLocal.TriggerRoll();
            peers.HostLocal.TriggerJump(true);
            peers.HostLocal.TriggerHitReact(4);
            peers.HostLocal.TriggerMisc(5);
            peers.HostLocal.TriggerSocial(2, fullBody: true);
            peers.HostLocal.TriggerDeath(3);
            peers.HostLocal.TriggerRevive();

            // Client triggers 7 distinct actions -> must replicate 1:1 (no double execution!) to ClientOnHost
            peers.ClientLocal.TriggerFire(1);
            peers.ClientLocal.TriggerThrowGrenade(2);
            peers.ClientLocal.TriggerRoll();
            peers.ClientLocal.TriggerSocial(3, fullBody: false);
            peers.ClientLocal.TriggerHitReact(2);
            peers.ClientLocal.TriggerDeath(1);
            peers.ClientLocal.TriggerRevive();

            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline &&
                   (peers.HostOnClient.RemoteActionRpcReceivedCount < 11 ||
                    peers.ClientOnHost.RemoteActionRpcReceivedCount < 7))
            {
                yield return null;
            }

            // Extra frames to detect any spurious duplicate RPC arrival
            for (int f = 0; f < 6; f++)
                yield return null;

            Assert.That(peers.HostOnClient.RemoteActionRpcReceivedCount, Is.EqualTo(11),
                "Host -> Client action RPC count must match 11 without drops or duplicates.");
            Assert.That(peers.ClientOnHost.RemoteActionRpcReceivedCount, Is.EqualTo(7),
                "Client -> Host action RPC count must match 7 without double-invocation on server.");
            Assert.That(peers.HostLocal.RemoteActionRpcReceivedCount, Is.EqualTo(0));
            Assert.That(peers.ClientLocal.RemoteActionRpcReceivedCount, Is.EqualTo(0));

            Assert.That(peers.HostOnClient.LastRemoteActionKind, Is.EqualTo(SoldierActionKind.Revive));
            Assert.That(peers.ClientOnHost.LastRemoteActionKind, Is.EqualTo(SoldierActionKind.Revive));
            LogAssert.NoUnexpectedReceived();
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

#if UNITY_EDITOR && LS_HAS_NGO
        private struct SessionPeers
        {
            public CoopNetworkBootstrap Host;
            public CoopNetworkBootstrap Client;
            public CoopThirdPersonBodyController HostLocal;
            public CoopThirdPersonBodyController ClientOnHost;
            public CoopThirdPersonBodyController ClientLocal;
            public CoopThirdPersonBodyController HostOnClient;
        }

        private IEnumerator StartTwoPlayerNgoSession(ushort preferredPort)
        {
            _peers = default;

            GameObject bootPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(bootPrefab, $"Missing bootstrap prefab at {BootstrapPrefabPath}");
            var baseBoot = bootPrefab.GetComponent<CoopNetworkBootstrap>();

            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, baseBoot.ThemeCatalog, out bool usedClone);
            ushort port = FindFreeUdpPort(preferredPort);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S036_Host", registerSingleton: true, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S036_Client", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);

            Assert.IsTrue(host.StartCoopHost(port), "Host failed to start on UDP loopback.");
            yield return null;
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port), "Client failed to start.");

            float deadline = Time.realtimeSinceStartup + 8f;
            CoopThirdPersonBodyController hostLocal = null;
            CoopThirdPersonBodyController clientOnHost = null;
            CoopThirdPersonBodyController clientLocal = null;
            CoopThirdPersonBodyController hostOnClient = null;

            while (Time.realtimeSinceStartup < deadline)
            {
                if (host.ConnectedClientCount == 2 && client.SessionState == CoopNetworkSessionState.ClientConnected)
                {
                    hostLocal = FindBodyControllerByOwnership(host.NetworkManager, expectOwner: true);
                    clientOnHost = FindBodyControllerByOwnership(host.NetworkManager, expectOwner: false);
                    clientLocal = FindBodyControllerByOwnership(client.NetworkManager, expectOwner: true);
                    hostOnClient = FindBodyControllerByOwnership(client.NetworkManager, expectOwner: false);

                    if (hostLocal != null && clientOnHost != null && clientLocal != null && hostOnClient != null)
                        break;
                }
                yield return null;
            }

            Assert.IsNotNull(hostLocal, "Host local player CoopThirdPersonBodyController missing.");
            Assert.IsNotNull(clientOnHost, "Client replica on Host missing.");
            Assert.IsNotNull(clientLocal, "Client local player CoopThirdPersonBodyController missing.");
            Assert.IsNotNull(hostOnClient, "Host replica on Client missing.");

            _peers = new SessionPeers
            {
                Host = host,
                Client = client,
                HostLocal = hostLocal,
                ClientOnHost = clientOnHost,
                ClientLocal = clientLocal,
                HostOnClient = hostOnClient
            };
        }

        private GameObject ResolveOrBuildPlayerPrefab(GameObject basePlayerPrefab, CoopPolygonThemeCatalog catalog, out bool usedRuntimeClone)
        {
            usedRuntimeClone = false;
            Assert.IsNotNull(basePlayerPrefab, "Base PlayerPrefab must exist.");

            var existingBody = basePlayerPrefab.GetComponent<CoopThirdPersonBodyController>();
            if (existingBody != null)
            {
                existingBody.ConfigureThemeCatalog(catalog);
                return basePlayerPrefab;
            }

            var holder = new GameObject("S036_RuntimePlayerPrefabHolder");
            holder.SetActive(false);
            _extraObjects.Add(holder);

            GameObject clone = UnityEngine.Object.Instantiate(basePlayerPrefab, holder.transform);
            clone.name = "S036_PF_Net_CoopPlayer";
            var body = clone.AddComponent<CoopThirdPersonBodyController>();
            body.ConfigureThemeCatalog(catalog);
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
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefab);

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
        }

        private static CoopThirdPersonBodyController FindBodyControllerByOwnership(NetworkManager nm, bool expectOwner)
        {
            if (nm == null || nm.SpawnManager == null)
                return null;

            foreach (NetworkObject netObj in nm.SpawnManager.SpawnedObjectsList)
            {
                if (netObj == null || !netObj.IsPlayerObject)
                    continue;
                if (netObj.IsOwner != expectOwner)
                    continue;

                if (netObj.TryGetComponent<CoopThirdPersonBodyController>(out var body))
                    return body;
            }
            return null;
        }

        private static void AssertBodyShadowMode(CoopThirdPersonBodyController body, ShadowCastingMode expectedMode)
        {
            Renderer[] renderers = body.CachedBodyRenderers;
            Assert.That(renderers, Is.Not.Null.And.Length.GreaterThan(0));
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null || renderers[i].name.Contains("VolumetricCone"))
                    continue;
                Assert.That(renderers[i].shadowCastingMode, Is.EqualTo(expectedMode),
                    $"Expected '{renderers[i].name}' shadowCastingMode={expectedMode}, got {renderers[i].shadowCastingMode}.");
            }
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
#endif
    }
}
