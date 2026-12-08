using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopRelayAndExfilSoloPlayModeTests
    {
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";
        private static int _sceneSeq;
        private static int _grantSeq = 910000;

        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        private readonly List<string> _tempDirs = new List<string>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            Scene isolated = SceneManager.CreateScene($"S031_RelayQuest_Isolated_{++_sceneSeq}");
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

            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();

            for (int i = _tempDirs.Count - 1; i >= 0; i--)
            {
                if (!string.IsNullOrEmpty(_tempDirs[i]) && Directory.Exists(_tempDirs[i]))
                    Directory.Delete(_tempDirs[i], recursive: true);
            }
            _tempDirs.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private CoopZombieMatchController CreateRig(
            out CoopPlayerController player,
            out CoopZombiesHud hud,
            out CoopRelayQuestController relayCtrl,
            out CoopRelayNodeInteractable[] nodes,
            out CoopExfilRadio exfilRadio)
        {
            var matchGo = Track(new GameObject("S031_Match"));
            var match = matchGo.AddComponent<CoopZombieMatchController>();
            var powerUpMgr = matchGo.AddComponent<CoopPowerUpManager>();
            var hitmarker = matchGo.AddComponent<CoopHitmarkerPresenter>();
            hud = matchGo.AddComponent<CoopZombiesHud>();

            var playerGo = Track(new GameObject("S031_Player"));
            playerGo.transform.position = new Vector3(0f, 0.5f, 0f);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            var cam = camGo.AddComponent<Camera>();
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
                camGo.AddComponent<AudioListener>();

            var flashGo = new GameObject("Flashlight");
            flashGo.transform.SetParent(camGo.transform, false);
            var flashlight = flashGo.AddComponent<Light>();
            flashlight.type = LightType.Spot;

            playerGo.AddComponent<CoopPlayerHealthController>();
            playerGo.AddComponent<CoopAmmoModProcessor>();
            playerGo.AddComponent<CoopOverclockUiOverlay>();
            playerGo.AddComponent<CoopInteractionSensor>();

            CoopPolygonThemeCatalog themeCatalog = Track(ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>());
            playerGo.AddComponent<CoopVfxPoolManager>().Initialize(themeCatalog);
            playerGo.AddComponent<WeaponRuntimeAdapter>();

            player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, flashlight, null);
            player.ConfigureHitmarkerPresenter(hitmarker);

            match.ConfigureSceneReferences(themeCatalog, Array.Empty<Light>(), null, player);
            powerUpMgr.Initialize(match, themeCatalog, seed: 2026);
            hud.ConfigureReferences(match, player, hitmarker);

            var relayGo = Track(new GameObject("S031_RelayQuestController"));
            relayCtrl = relayGo.AddComponent<CoopRelayQuestController>();

            nodes = new CoopRelayNodeInteractable[BalanceCatalog.RelayNodeCount];
            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
            Material sharedRingMat = Track(new Material(urpUnlit));
            Material sharedBeamMat = Track(new Material(urpUnlit));
            Material sharedConsoleMat = Track(new Material(urpUnlit));

            for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
            {
                var nodeGo = Track(new GameObject($"RelayNode_{i}"));
                nodeGo.transform.position = new Vector3(i * 20f, 0f, 0f);
                var box = nodeGo.AddComponent<BoxCollider>();
                box.size = new Vector3(1.1f, 2f, 1.1f);

                var consoleGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                consoleGo.transform.SetParent(nodeGo.transform, false);
                UnityEngine.Object.DestroyImmediate(consoleGo.GetComponent<Collider>());
                var consoleRend = consoleGo.GetComponent<Renderer>();
                consoleRend.sharedMaterial = sharedConsoleMat;

                var beamGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beamGo.transform.SetParent(nodeGo.transform, false);
                UnityEngine.Object.DestroyImmediate(beamGo.GetComponent<Collider>());
                var beamRend = beamGo.GetComponent<Renderer>();
                beamRend.sharedMaterial = sharedBeamMat;
                beamGo.SetActive(false);

                var ringGo = new GameObject("Ring");
                ringGo.transform.SetParent(nodeGo.transform, false);
                var lr = ringGo.AddComponent<LineRenderer>();
                lr.sharedMaterial = sharedRingMat;
                lr.enabled = false;

                var lightGo = new GameObject("BeaconLight");
                lightGo.transform.SetParent(nodeGo.transform, false);
                var beacon = lightGo.AddComponent<Light>();
                beacon.type = LightType.Point;

                var node = nodeGo.AddComponent<CoopRelayNodeInteractable>();
                node.Configure(i, $"Zone_{i}", BalanceCatalog.RelayDefenseRadiusMeters, relayCtrl, consoleRend, beamRend, lr, beacon);
                nodes[i] = node;
            }

            relayCtrl.BindMatch(match);
            relayCtrl.RegisterNodes(nodes);

            var exfilGo = Track(new GameObject("S031_ExfilRadio"));
            exfilGo.transform.position = new Vector3(-15f, 0f, 0f);
            exfilGo.AddComponent<BoxCollider>();
            exfilRadio = exfilGo.AddComponent<CoopExfilRadio>();

            return match;
        }

        private static void GrantSp(CoopZombieMatchController match, int amount)
        {
            match.Escrow.RefundSignalPoints(new CommandId(0, ++_grantSeq), match.LocalPlayerId, amount);
        }

        private static void AdvanceMatchToWave(CoopZombieMatchController match, int targetWave)
        {
            int outerGuard = 0;
            while (match.CurrentWave < targetWave && outerGuard++ < 64)
            {
                if (match.Phase == MatchPhase.Lobby ||
                    match.Phase == MatchPhase.Intermission ||
                    match.Phase == MatchPhase.EndlessMode)
                {
                    match.WaveDirector.BeginNextWave();
                    continue;
                }

                for (int i = match.ActiveAgents.Count - 1; i >= 0; i--)
                {
                    CoopZombieAgent agent = match.ActiveAgents[i];
                    if (agent != null)
                        match.WaveDirector.RegisterZombieKilled(agent.EntityId, out _);
                }

                int innerGuard = 0;
                while (match.Phase != MatchPhase.Intermission && innerGuard++ < 2000)
                {
                    if (match.WaveDirector.TrySpawnNext(out int eid, out _))
                    {
                        match.WaveDirector.RegisterZombieKilled(eid, out _);
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator SoloRelayQuest_PowerLock_RingPauseGrace_Rewards_SkyBeam_AndExfilGate_WorkEndToEnd()
        {
            CoopZombieMatchController match = CreateRig(
                out CoopPlayerController player,
                out CoopZombiesHud hud,
                out CoopRelayQuestController relayCtrl,
                out CoopRelayNodeInteractable[] nodes,
                out CoopExfilRadio exfilRadio);

            yield return null;

            // 1. Power Off Lock + HUD Objective
            Assert.That(match.PowerGridOnline, Is.False);
            Assert.That(nodes[0].CanExecute(match, player), Is.False);
            Assert.That(nodes[0].GetPrompt(match, player), Is.EqualTo("Requires Facility Power Grid"));
            Assert.That(nodes[0].TryInteract(match, player), Is.False);
            Assert.That(hud.RefreshObjectiveLabel(match, out _), Is.EqualTo("OBJECTIVE: Restore Facility Power Grid (1500 SP)"));

            // 2. Activate Power -> AlignNodes
            GrantSp(match, BalanceCatalog.GeneratorActivationCostSp);
            Assert.That(match.TryActivatePower(), Is.True);
            Assert.That(match.PowerGridOnline, Is.True);
            Assert.That(relayCtrl.Stage, Is.EqualTo(RelayQuestStage.AlignNodes));
            Assert.That(nodes[0].CanExecute(match, player), Is.True);
            Assert.That(nodes[0].GetPrompt(match, player), Is.EqualTo("[E] Align Relay Node [1/3]"));
            Assert.That(hud.RefreshObjectiveLabel(match, out _), Is.EqualTo("OBJECTIVE: Align Relay Nodes (0/3)"));

            // 3. Start Node 0 inside 8m ring, build to 50%, step outside for 5s (0% decay), wait past 8s (-3%/s)
            player.transform.position = nodes[0].transform.position + new Vector3(2f, 0.5f, 0f);
            Physics.SyncTransforms();
            Assert.That(nodes[0].TryInteract(match, player), Is.True);
            Assert.That(nodes[0].IsDefenseRingVisible, Is.True);

            relayCtrl.SimulateHostTick(10.0f);
            Assert.That(relayCtrl.ActiveProgress01, Is.EqualTo(0.50f).Within(1e-3f));

            // Step outside 8m ring -> PausedGrace
            player.transform.position = nodes[0].transform.position + new Vector3(12f, 0.5f, 0f);
            Physics.SyncTransforms();
            relayCtrl.SimulateHostTick(5.0f);
            Assert.That(relayCtrl.IsActiveNodePaused, Is.True);
            Assert.That(relayCtrl.ActiveProgress01, Is.EqualTo(0.50f).Within(1e-3f));
            Assert.That(hud.RefreshObjectiveLabel(match, out _), Is.EqualTo("OBJECTIVE: Align Relay Nodes (0/3) — [PAUSED — Return to 8m Ring]"));

            // Cross 8s grace -> +5s (3s past grace) -> -6% decay (0.44)
            relayCtrl.SimulateHostTick(5.0f);
            Assert.That(relayCtrl.ActiveProgress01, Is.EqualTo(0.44f).Within(1e-3f));

            // Re-enter ring & complete Node 0 (+500 SP / +25 Salvage + Cyan Sky-Beam)
            int spBefore = match.GetLocalLedger().SignalPoints;
            int salvageBefore = match.GetLocalLedger().Salvage;

            player.transform.position = nodes[0].transform.position + new Vector3(1f, 0.5f, 0f);
            Physics.SyncTransforms();
            relayCtrl.SimulateHostTick(12.0f);

            Assert.That(relayCtrl.IsNodeAligned(0), Is.True);
            Assert.That(nodes[0].IsSkyBeamActive, Is.True, "Aligned Relay Node must activate Cyan Sky-Beam.");
            Assert.That(nodes[0].IsDefenseRingVisible, Is.False);
            Assert.That(nodes[0].GetPrompt(match, player), Is.EqualTo("Relay Node ONLINE"));
            Assert.That(match.GetLocalLedger().SignalPoints - spBefore, Is.EqualTo(BalanceCatalog.RelayRewardSp));
            Assert.That(match.GetLocalLedger().Salvage - salvageBefore, Is.EqualTo(BalanceCatalog.RelayRewardSalvage));

            // Complete Node 1, verify Exfil STILL locked even at Wave 15 when only 2/3 aligned
            player.transform.position = nodes[1].transform.position;
            Physics.SyncTransforms();
            Assert.That(nodes[1].TryInteract(match, player), Is.True);
            relayCtrl.SimulateHostTick(20.0f);
            Assert.That(relayCtrl.AlignedNodeCount, Is.EqualTo(2));

            AdvanceMatchToWave(match, 15);
            Assert.That(match.CurrentWave, Is.EqualTo(15));
            Assert.That(exfilRadio.CanExecute(match, player), Is.False);
            Assert.That(exfilRadio.GetPrompt(match, player), Is.EqualTo("Exfil Locked — Align 3 Relay Nodes (2/3)"));
            Assert.That(exfilRadio.TryInteract(match, player), Is.False);

            // Complete Node 2 at Wave 15 -> ExfilUnlocked + HUD ready
            player.transform.position = nodes[2].transform.position;
            Physics.SyncTransforms();
            Assert.That(nodes[2].TryInteract(match, player), Is.True);
            relayCtrl.SimulateHostTick(20.0f);

            Assert.That(relayCtrl.AreAllNodesAligned, Is.True);
            Assert.That(nodes[2].IsSkyBeamActive, Is.True);
            Assert.That(relayCtrl.Stage, Is.EqualTo(RelayQuestStage.ExfilUnlocked));
            Assert.That(hud.RefreshObjectiveLabel(match, out _), Is.EqualTo("OBJECTIVE: Exfil Ready — Activate Exfil Radio"));
            Assert.That(exfilRadio.CanExecute(match, player), Is.True);
            Assert.That(exfilRadio.TryInteract(match, player), Is.True);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.ExfilSiege));
        }

        [UnityTest]
        public IEnumerator SquadRelayProgress_SurvivesInitiatorDownedAndBleedout()
        {
            CoopZombieMatchController match = CreateRig(
                out CoopPlayerController player,
                out _,
                out CoopRelayQuestController relayCtrl,
                out CoopRelayNodeInteractable[] nodes,
                out _);

            yield return null;

            var teammateId = new MatchPlayerId(2);
            match.Escrow.RegisterPlayer(teammateId, startingSp: 1000, isSoloMatch: false);

            GrantSp(match, BalanceCatalog.GeneratorActivationCostSp);
            Assert.That(match.TryActivatePower(), Is.True);

            // Slot 1 starts Node 0 and progresses to 50%
            player.transform.position = nodes[0].transform.position;
            Physics.SyncTransforms();
            Assert.That(nodes[0].TryInteract(match, player), Is.True);
            relayCtrl.SimulateHostTick(10.0f, livingPlayersInsideOverride: 1);
            Assert.That(relayCtrl.ActiveProgress01, Is.EqualTo(0.50f).Within(1e-3f));

            // Initiator (Slot 1) goes downed and bleeds out completely (IsDead = true)
            match.Escrow.EnterDownedState(match.LocalPlayerId);
            match.Escrow.TickDownedState(match.LocalPlayerId, BalanceCatalog.DownedBleedoutSeconds);
            Assert.That(match.GetLocalLedger().IsDead, Is.True);

            // Squad progress remains at 50%, and living teammate inside ring finishes the remaining 10s
            Assert.That(relayCtrl.ActiveProgress01, Is.EqualTo(0.50f).Within(1e-3f));
            relayCtrl.SimulateHostTick(10.0f, livingPlayersInsideOverride: 1);

            Assert.That(relayCtrl.IsNodeAligned(0), Is.True);
            Assert.That(nodes[0].IsSkyBeamActive, Is.True);
            Assert.That(match.Escrow.GetPlayer(teammateId).SignalPoints, Is.EqualTo(1000 + BalanceCatalog.RelayRewardSp));
            Assert.That(match.Escrow.GetPlayer(teammateId).Salvage, Is.EqualTo(BalanceCatalog.RelayRewardSalvage));
        }

        [UnityTest]
        public IEnumerator ArenaScene_ContainsThreeRelayNodesControllerAndThemeCatalogBindings()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(ArenaScenePath, LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone)
                yield return null;

            CoopZombieMatchController match = UnityEngine.Object.FindAnyObjectByType<CoopZombieMatchController>();
            CoopRelayQuestController relayCtrl = UnityEngine.Object.FindAnyObjectByType<CoopRelayQuestController>();
            CoopRelayNodeInteractable[] nodes = UnityEngine.Object.FindObjectsByType<CoopRelayNodeInteractable>();

            Assert.That(match, Is.Not.Null);
            Assert.That(relayCtrl, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopRelayQuestController.");
            Assert.That(nodes.Length, Is.EqualTo(BalanceCatalog.RelayNodeCount), "CZ_Arena_AshCreek must contain 3 Relay Nodes.");
            Assert.That(match.ThemeCatalog, Is.Not.Null);
            Assert.That(match.ThemeCatalog.RelayNodePrefab, Is.Not.Null);
            Assert.That(match.ThemeCatalog.RelaySkyBeamMaterial, Is.Not.Null);
            Assert.That(match.ThemeCatalog.RelayRingMaterial, Is.Not.Null);
        }

        private CoopZombieMatchController CreateS032Rig(
            out CoopPlayerController player,
            out CoopZombiesHud hud,
            out CoopRelayQuestController relayCtrl,
            out CoopRelayNodeInteractable[] nodes,
            out CoopExfilRadio exfilRadio,
            out CoopExfilSiegeController siegeCtrl,
            out CoopMatchSummaryUi summaryUi,
            out CoopSessionResilienceController resilienceCtrl,
            out string profileDir,
            out SteamAccountId accountId)
        {
            CoopZombieMatchController match = CreateRig(out player, out hud, out relayCtrl, out nodes, out exfilRadio);

            profileDir = Path.Combine(Path.GetTempPath(), "ls_cz_pm_s032_" + Guid.NewGuid().ToString("N"));
            _tempDirs.Add(profileDir);
            accountId = new SteamAccountId(76561198000000777UL);

            resilienceCtrl = match.SessionResilienceController ?? match.gameObject.AddComponent<CoopSessionResilienceController>();
            resilienceCtrl.BindMatchController(match);
            resilienceCtrl.ConfigureLocalProfilePersistence(profileDir, accountId, "map_ash_creek", autoFlushOnWaveClear: true);

            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Universal Render Pipeline/Lit");
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? urpUnlit;
            Material padRingMat = Track(new Material(urpUnlit));
            Material beaconMat = Track(new Material(urpLit));
            match.ThemeCatalog.ExfilPadRingMaterial = padRingMat;
            match.ThemeCatalog.ExfilBeaconMaterial = beaconMat;

            var padGo = Track(new GameObject("ExfilPadPerimeter"));
            padGo.transform.position = exfilRadio.transform.position;
            var ringLine = padGo.AddComponent<LineRenderer>();
            ringLine.sharedMaterial = padRingMat;
            ringLine.enabled = false;

            var flareGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            flareGo.transform.SetParent(padGo.transform, false);
            UnityEngine.Object.DestroyImmediate(flareGo.GetComponent<Collider>());
            var flareRend = flareGo.GetComponent<Renderer>();
            flareRend.sharedMaterial = beaconMat;
            flareRend.enabled = false;

            var padLightGo = new GameObject("ExfilPadLight");
            padLightGo.transform.SetParent(padGo.transform, false);
            var padLight = padLightGo.AddComponent<Light>();
            padLight.type = LightType.Point;
            padLight.enabled = false;

            var summaryGo = Track(new GameObject("S032_MatchSummaryUi"));
            summaryUi = summaryGo.AddComponent<CoopMatchSummaryUi>();
            summaryUi.Configure(match);

            var siegeGo = Track(new GameObject("S032_ExfilSiegeController"));
            siegeCtrl = siegeGo.AddComponent<CoopExfilSiegeController>();
            siegeCtrl.ConfigureReferences(
                match,
                relayCtrl,
                exfilRadio,
                padGo.transform,
                ringLine,
                new[] { flareRend },
                padLight,
                summaryUi);

            return match;
        }

        private static void UnlockPowerAndRelaysAtWave(
            CoopZombieMatchController match,
            CoopPlayerController player,
            CoopRelayQuestController relayCtrl,
            CoopRelayNodeInteractable[] nodes,
            int targetWave)
        {
            GrantSp(match, BalanceCatalog.GeneratorActivationCostSp);
            Assert.That(match.TryActivatePower(), Is.True);

            for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
            {
                player.transform.position = nodes[i].transform.position;
                Physics.SyncTransforms();
                Assert.That(nodes[i].TryInteract(match, player), Is.True);
                relayCtrl.SimulateHostTick(BalanceCatalog.RelayDefenseDurationSeconds);
                Assert.That(relayCtrl.IsNodeAligned(i), Is.True);
            }

            AdvanceMatchToWave(match, targetWave);
        }

        [UnityTest]
        public IEnumerator SoloExfilSiege_EndToEnd_PowerRelays_W15InstantVote_90sSiege_SignalHusk_OvertimeClear_Victory15xXp_SummaryAndRetry()
        {
            CoopZombieMatchController match = CreateS032Rig(
                out CoopPlayerController player,
                out _,
                out CoopRelayQuestController relayCtrl,
                out CoopRelayNodeInteractable[] nodes,
                out CoopExfilRadio exfilRadio,
                out CoopExfilSiegeController siegeCtrl,
                out CoopMatchSummaryUi summaryUi,
                out CoopSessionResilienceController resilienceCtrl,
                out string profileDir,
                out SteamAccountId accountId);

            yield return null;

            UnlockPowerAndRelaysAtWave(match, player, relayCtrl, nodes, 15);
            Assert.That(exfilRadio.GetPrompt(match, player), Is.EqualTo("[E] Call Emergency Exfil (90s Siege)"));

            // 1P Solo instant vote acceptance -> 90s Siege starts immediately
            Assert.That(exfilRadio.TryInteract(match, player), Is.True);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.ExfilSiege));
            Assert.That(siegeCtrl.IsVoteActive, Is.False);
            Assert.That(siegeCtrl.IsPadPerimeterVisible, Is.True);
            Assert.That(siegeCtrl.ExfilRemainingSeconds, Is.EqualTo(BalanceCatalog.ExfilSiegeDurationSeconds).Within(1e-2f));

            // Simulate kills for XP + mastery tracking
            resilienceCtrl.RecordAuthoritativeKill(1, "wpn_ar556_carbine", isHeadshot: true);
            resilienceCtrl.RecordAuthoritativeKill(1, "wpn_ar556_carbine", isHeadshot: false);

            // Step to 60s remaining -> guaranteed 1x SignalHusk Boss spawn
            ExfilSiegeTickResult at60 = siegeCtrl.SimulateHostTick(30.0f, padZombieOverride: 2);
            Assert.That(at60.ShouldSpawnExfilSignalHusk, Is.True);
            Assert.That(siegeCtrl.HasSpawnedExfilSignalHusk, Is.True);

            bool hasSignalHusk = false;
            for (int i = 0; i < match.ActiveAgents.Count; i++)
            {
                if (match.ActiveAgents[i] != null && match.ActiveAgents[i].Archetype == ZombieArchetype.SignalHusk)
                {
                    hasSignalHusk = true;
                    break;
                }
            }
            Assert.That(hasSignalHusk, Is.True, "60s Exfil mark must spawn 1x SignalHusk Boss.");

            // Step remaining 60s with 1 zombie inside Exfil Pad -> 15s Overtime
            ExfilSiegeTickResult enterOvertime = siegeCtrl.SimulateHostTick(60.0f, padZombieOverride: 1);
            Assert.That(enterOvertime.EnteredOvertimeThisTick, Is.True);
            Assert.That(siegeCtrl.IsOvertimeActive, Is.True);
            Assert.That(exfilRadio.GetPrompt(match, player), Does.Contain("OVERTIME"));

            // Clear remaining pad zombie during overtime -> VictoryExfil (1.5x XP + Summary UI)
            ExfilSiegeTickResult victory = siegeCtrl.SimulateHostTick(1.0f, padZombieOverride: 0);
            Assert.That(victory.VictoryTriggeredThisTick, Is.True);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.VictoryExfil));
            Assert.That(summaryUi.IsVisible, Is.True);
            Assert.That(summaryUi.HeaderText, Is.EqualTo(CoopMatchSummaryUi.VictoryHeaderLabel));
            Assert.That(summaryUi.CurrentData.BonusXp, Is.GreaterThan(0L));
            Assert.That(Cursor.visible, Is.True);

            var store = new MetaProfileStore(profileDir);
            MetaProfileData saved = store.LoadOrRecover(accountId).Profile;
            Assert.That(saved.AccountXp, Is.EqualTo(summaryUi.CurrentData.TotalEarnedXp));
            Assert.That(saved.MapExfilBadges.Contains("ash_creek_exfil"), Is.True);
            Assert.That(saved.MapFastestExfilSeconds.ContainsKey("map_ash_creek"), Is.True);

            // Retry resets cleanly
            summaryUi.TriggerRetry();
            Assert.That(summaryUi.IsVisible, Is.False);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Intermission));
            Assert.That(player.CursorLocked, Is.True);
        }

        [UnityTest]
        public IEnumerator SoloExfilSiege_OvertimeTimeout_SafeEndlessFallback_AllowsWave16AndReExfil()
        {
            CoopZombieMatchController match = CreateS032Rig(
                out CoopPlayerController player,
                out _,
                out CoopRelayQuestController relayCtrl,
                out CoopRelayNodeInteractable[] nodes,
                out CoopExfilRadio exfilRadio,
                out CoopExfilSiegeController siegeCtrl,
                out CoopMatchSummaryUi summaryUi,
                out _,
                out _,
                out _);

            yield return null;

            UnlockPowerAndRelaysAtWave(match, player, relayCtrl, nodes, 15);
            Assert.That(exfilRadio.TryInteract(match, player), Is.True);

            siegeCtrl.SimulateHostTick(90.0f, padZombieOverride: 3);
            Assert.That(siegeCtrl.IsOvertimeActive, Is.True);

            ExfilSiegeTickResult timeout = siegeCtrl.SimulateHostTick(15.0f, padZombieOverride: 2);
            Assert.That(timeout.TimedOutToEndlessThisTick, Is.True);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.EndlessMode));
            Assert.That(match.WaveDirector.IsEndlessModeSelected, Is.True);
            Assert.That(relayCtrl.Stage, Is.EqualTo(RelayQuestStage.ExfilUnlocked));
            Assert.That(summaryUi.IsVisible, Is.False);
            Assert.That(match.BannerMessage, Does.Contain("ENDLESS MODE ACTIVE"));

            // Advance into Wave 16 and confirm Exfil can be re-triggered
            AdvanceMatchToWave(match, 16);
            Assert.That(match.CurrentWave, Is.EqualTo(16));
            Assert.That(exfilRadio.CanExecute(match, player), Is.True);
            Assert.That(exfilRadio.TryInteract(match, player), Is.True);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.ExfilSiege));
        }

        [UnityTest]
        public IEnumerator SquadExfilVote_TwoAndFourPlayer_MajorityAcceptAndTieToEndless()
        {
            CoopZombieMatchController match = CreateS032Rig(
                out CoopPlayerController player,
                out _,
                out CoopRelayQuestController relayCtrl,
                out CoopRelayNodeInteractable[] nodes,
                out CoopExfilRadio exfilRadio,
                out CoopExfilSiegeController siegeCtrl,
                out _,
                out _,
                out _,
                out _);

            yield return null;

            UnlockPowerAndRelaysAtWave(match, player, relayCtrl, nodes, 15);

            // 2P: 1 Yes vs 1 No -> Endless Mode
            match.Escrow.RegisterPlayer(new MatchPlayerId(2), startingSp: 500, isSoloMatch: false);
            siegeCtrl.StartExfilVote(1);
            Assert.That(siegeCtrl.IsVoteActive, Is.True);
            Assert.That(exfilRadio.GetPrompt(match, player), Does.Contain("Exfil Vote Active"));

            siegeCtrl.CastVote(2, accept: false);
            Assert.That(siegeCtrl.IsVoteActive, Is.False);
            Assert.That(match.WaveDirector.IsEndlessModeSelected, Is.True);
            Assert.That(match.Phase, Is.Not.EqualTo(MatchPhase.ExfilSiege));

            // 4P: 3 Yes vs 1 No -> Exfil Siege starts
            match.Escrow.RegisterPlayer(new MatchPlayerId(3), startingSp: 500, isSoloMatch: false);
            match.Escrow.RegisterPlayer(new MatchPlayerId(4), startingSp: 500, isSoloMatch: false);
            siegeCtrl.StartExfilVote(1);
            Assert.That(siegeCtrl.IsVoteActive, Is.True);

            siegeCtrl.CastVote(2, accept: true);
            siegeCtrl.CastVote(3, accept: false);
            siegeCtrl.CastVote(4, accept: true);

            Assert.That(siegeCtrl.IsVoteActive, Is.False);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.ExfilSiege));
        }

        [UnityTest]
        public IEnumerator SquadWipe_Persists1xXp_ShowsSummaryUi_AndSafeLobbyFallback()
        {
            CoopZombieMatchController match = CreateS032Rig(
                out CoopPlayerController player,
                out _,
                out _,
                out _,
                out _,
                out _,
                out CoopMatchSummaryUi summaryUi,
                out CoopSessionResilienceController resilienceCtrl,
                out string profileDir,
                out SteamAccountId accountId);

            yield return null;

            resilienceCtrl.RecordAuthoritativeKill(1, "wpn_m9_9mm", isHeadshot: true);
            resilienceCtrl.RecordAuthoritativeWaveCleared(3);

            // Spend/consume solo self-revive so lethal damage triggers immediate SquadWipe
            PlayerMatchLedger ledger = match.GetLocalLedger();
            while (ledger.SelfReviveCharges > 0)
            {
                match.Escrow.EnterDownedState(match.LocalPlayerId);
                Assert.That(
                    match.Escrow.TryConsumeSoloSelfRevive(new CommandId(1, ++_grantSeq), match.LocalPlayerId),
                    Is.EqualTo(TransactionStatus.Committed));
            }

            match.NotifyPlayerDamaged(1000, Vector3.forward, ZombieArchetype.SignalHusk);
            yield return null;

            Assert.That(match.Phase, Is.EqualTo(MatchPhase.SquadWipe));
            Assert.That(summaryUi.IsVisible, Is.True);
            Assert.That(summaryUi.HeaderText, Is.EqualTo(CoopMatchSummaryUi.SquadWipeHeaderLabel));
            Assert.That(summaryUi.CurrentData.BonusXp, Is.EqualTo(0L));

            var store = new MetaProfileStore(profileDir);
            MetaProfileData saved = store.LoadOrRecover(accountId).Profile;
            Assert.That(saved.AccountXp, Is.EqualTo(summaryUi.CurrentData.TotalEarnedXp));
            Assert.That(saved.MapExfilBadges.Contains("ash_creek_exfil"), Is.False);

            summaryUi.TriggerReturnToLobby();
            Assert.That(summaryUi.LastLobbyFallbackUsed, Is.EqualTo(!CoopMatchSummaryUi.CanLoadLobbyScene()));
            Assert.That(summaryUi.IsVisible, Is.False);
        }

        [UnityTest]
        public IEnumerator ArenaScene_ContainsS032ExfilSiegeControllerSummaryUiPadAndMaterials()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync(ArenaScenePath, LoadSceneMode.Single);
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone)
                yield return null;

            CoopZombieMatchController match = UnityEngine.Object.FindAnyObjectByType<CoopZombieMatchController>();
            CoopExfilSiegeController siegeCtrl = UnityEngine.Object.FindAnyObjectByType<CoopExfilSiegeController>();
            CoopMatchSummaryUi summaryUi = UnityEngine.Object.FindAnyObjectByType<CoopMatchSummaryUi>();
            CoopExfilRadio exfilRadio = UnityEngine.Object.FindAnyObjectByType<CoopExfilRadio>();

            Assert.That(match, Is.Not.Null);
            Assert.That(siegeCtrl, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopExfilSiegeController.");
            Assert.That(summaryUi, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopMatchSummaryUi.");
            Assert.That(exfilRadio, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopExfilRadio.");
            Assert.That(match.ThemeCatalog, Is.Not.Null);
            Assert.That(match.ThemeCatalog.ExfilPadRingMaterial, Is.Not.Null);
            Assert.That(match.ThemeCatalog.ExfilBeaconMaterial, Is.Not.Null);
        }
    }
}
