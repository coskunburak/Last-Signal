using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopStationsAndPerksPlayModeTests
    {
        private static int _sceneSeq;
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        private readonly List<NavMeshSurface> _surfaces = new List<NavMeshSurface>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            NavMesh.RemoveAllNavMeshData();
            Scene isolated = SceneManager.CreateScene($"S017_Stations_Isolated_{++_sceneSeq}");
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
                    for (int frames = 0; frames < 30 && unload != null && !unload.isDone; frames++)
                        yield return null;
                }
            }

            NavMesh.RemoveAllNavMeshData();
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            CoopSeveredLimbPool.Instance?.ClearAllLimbs();

            for (int i = 0; i < _surfaces.Count; i++)
            {
                if (_surfaces[i] != null)
                    _surfaces[i].RemoveData();
            }
            _surfaces.Clear();
            NavMesh.RemoveAllNavMeshData();

            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private CoopPolygonThemeCatalog CreateRuntimeThemeCatalog()
        {
            return Track(ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>());
        }

        private CoopZombieMatchController CreateMatchWithPlayer(
            string prefix,
            out CoopPlayerController player,
            out Camera cam,
            Light[] floodlights = null,
            GameObject powerSignifier = null,
            bool addHud = false)
        {
            var matchGo = Track(new GameObject(prefix + "_Match"));
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = Track(new GameObject(prefix + "_Player"));
            playerGo.transform.position = new Vector3(0f, 1.0f, 0f);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            cam = camGo.AddComponent<Camera>();

            var flashGo = new GameObject("PlayerFlashlight");
            flashGo.transform.SetParent(camGo.transform, false);
            var flashlight = flashGo.AddComponent<Light>();
            flashlight.type = LightType.Spot;
            flashlight.enabled = true;

            playerGo.AddComponent<CoopPlayerHealthController>();
            playerGo.AddComponent<CoopAmmoModProcessor>();
            playerGo.AddComponent<CoopOverclockUiOverlay>();
            playerGo.AddComponent<CoopInteractionSensor>();
            playerGo.AddComponent<CoopVfxPoolManager>().Initialize(CreateRuntimeThemeCatalog());
            playerGo.AddComponent<WeaponRuntimeAdapter>();

            player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, flashlight, null);

            if (addHud)
            {
                var hud = matchGo.AddComponent<CoopZombiesHud>();
                hud.ConfigureReferences(match, player, null);
            }

            match.ConfigureSceneReferences(CreateRuntimeThemeCatalog(), floodlights ?? Array.Empty<Light>(), powerSignifier, player);
            return match;
        }

        private CoopZombieAgent SpawnTestZombie(
            string name,
            Vector3 position,
            int entityId,
            ZombieArchetype archetype,
            float maxHp,
            CoopZombieMatchController match,
            Transform targetPlayer)
        {
            var go = Track(new GameObject(name));
            go.transform.position = position;

            go.AddComponent<ZombieHealth>();
            go.AddComponent<ZombieDismemberment>();
            var agent = go.AddComponent<CoopZombieAgent>();
            go.AddComponent<ZombieRuntimeAdapter>();
            go.AddComponent<CoopDismembermentBridge>();
            go.AddComponent<CoopArchetypeBehaviors>();
            if (archetype == ZombieArchetype.Stalker)
                go.AddComponent<CoopAuditoryMemoryBridge>();
            if (archetype == ZombieArchetype.SignalHusk)
                go.AddComponent<CoopSignalHuskBossController>();

            ZombieArchetypeSpec spec = match.Catalog.Zombies[archetype];
            agent.Initialize(entityId, archetype, maxHp, spec, match, null, targetPlayer, match.ThemeCatalog);
            match.RegisterDynamicAgent(agent);
            return agent;
        }

        private static int _grantCmdSeq = 50000;
        private static void GrantFunds(CoopZombieMatchController match, int sp, int salvage = 0)
        {
            int steps = Mathf.CeilToInt(sp / 500f);
            for (int i = 0; i < steps; i++)
                match.Escrow.AwardCombatAction(new CommandId(0, ++_grantCmdSeq), match.LocalPlayerId, CombatRewardType.RelayQuestStep, false);
            if (salvage > 0)
                match.Escrow.GrantSalvage(match.LocalPlayerId, salvage);
        }

        private static int CountMissingScriptBehaviours(Scene scene)
        {
            int missing = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int r = 0; r < roots.Length; r++)
            {
                MonoBehaviour[] behaviours = roots[r].GetComponentsInChildren<MonoBehaviour>(true);
                for (int b = 0; b < behaviours.Length; b++)
                {
                    if (behaviours[b] == null)
                        missing++;
                }
            }
            return missing;
        }

        [UnityTest]
        public IEnumerator WP01_InteractionPriorityStack_ReviveOverridesBarricade_ParallelStationAndBarricade_AndQuickHandsRepairSpeed()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP01", out CoopPlayerController player, out Camera cam);
            yield return null;

            GrantFunds(match, sp: 10000);

            // Damaged Barricade Window at 1.8m ahead
            var barGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            barGo.name = "WP01_Barricade";
            barGo.transform.position = new Vector3(0f, 1.4f, 1.8f);
            barGo.GetComponent<Collider>().isTrigger = true;
            var bar = barGo.AddComponent<CoopBarricadeWindow>();
            bar.Configure("wp01_win", "courtyard", null, null, Array.Empty<GameObject>());
            match.RegisterDynamicBarricade(bar);
            match.DamageBarricade(bar.SocketId);
            match.DamageBarricade(bar.SocketId);
            match.DamageBarricade(bar.SocketId);
            Assert.That(match.GetBarricadePlanks(bar.SocketId), Is.EqualTo(3));

            // WallBuy Station at 1.6m ahead (slightly left, still inside view cone)
            var wallGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wallGo.name = "WP01_WallBuy";
            wallGo.transform.position = new Vector3(-0.35f, 1.4f, 1.6f);
            wallGo.GetComponent<Collider>().isTrigger = true;
            var wallBuy = wallGo.AddComponent<CoopWallBuy>();
            wallBuy.Configure("wpn_m870_pump");

            // Downed Teammate Interactable at 1.7m ahead
            var downedGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            downedGo.name = "WP01_DownedTeammate";
            downedGo.transform.position = new Vector3(0.25f, 1.4f, 1.7f);
            downedGo.GetComponent<Collider>().isTrigger = true;
            var downed = downedGo.AddComponent<CoopDownedTeammateInteractable>();
            downed.Configure(2, "Voss", isDowned: true);

            Physics.SyncTransforms();

            CoopInteractionSensor sensor = player.InteractionSensor;
            Assert.That(sensor, Is.Not.Null);

            // 1. Revive overrides Barricade and WallBuy
            sensor.TickProbe(cam.transform, 0.016f, allowInputExecution: false);
            Assert.That(sensor.CurrentPriority, Is.EqualTo(InteractPriority.ReviveTeammate));
            Assert.That(sensor.ActiveReviveTarget, Is.EqualTo(downed));
            Assert.That(sensor.ActiveBarricadeTarget, Is.Null, "Revive must suppress parallel Barricade prompt.");
            Assert.That(sensor.ActiveStationTarget, Is.Null);

            // 2. Clear downed teammate -> Barricade [HOLD F] & WallBuy [E] operate cleanly in parallel
            downed.SetDownedState(false);
            sensor.TickProbe(cam.transform, 0.016f, allowInputExecution: false);
            Assert.That(sensor.ActiveReviveTarget, Is.Null);
            Assert.That(sensor.ActiveBarricadeTarget, Is.EqualTo(bar));
            Assert.That(sensor.ActiveStationTarget, Is.EqualTo(wallBuy));
            Assert.That(sensor.PrimaryPrompt, Does.Contain("[E]"));
            Assert.That(sensor.ParallelBarricadePrompt, Does.Contain("[HOLD F]"));

            // 3. Verify 0.95s repair without QuickHands
            int spBefore = match.GetLocalLedger().SignalPoints;
            Assert.That(sensor.TryRepairBarricadeStep(bar, 0.50f), Is.False);
            Assert.That(match.GetBarricadePlanks(bar.SocketId), Is.EqualTo(3));
            Assert.That(sensor.TryRepairBarricadeStep(bar, 0.46f), Is.True, "0.96s total must complete 0.95s repair.");
            Assert.That(match.GetBarricadePlanks(bar.SocketId), Is.EqualTo(4));
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBefore + BalanceCatalog.BarricadeRepairSpReward));

            // 4. Verify 0.57s repair with QuickHands
            Assert.That(match.TryActivatePower(), Is.True);
            Assert.That(match.TryBuyPerk(PerkType.QuickHands), Is.True);
            Assert.That(CoopWeaponLoadout.GetEffectiveBarricadeRepairSeconds(match.GetLocalLedger()), Is.EqualTo(0.57f).Within(0.001f));

            Assert.That(sensor.TryRepairBarricadeStep(bar, 0.45f), Is.False);
            Assert.That(sensor.TryRepairBarricadeStep(bar, 0.13f), Is.True, "0.58s total must complete 0.57s QuickHands repair.");
            Assert.That(match.GetBarricadePlanks(bar.SocketId), Is.EqualTo(5));

            // 5. Verify 150 SP/wave cap still permits physical plank repair after cap
            while (match.GetLocalLedger().BarricadeSpEarnedThisWave < BalanceCatalog.BarricadeWaveSpCap)
            {
                match.DamageBarricade(bar.SocketId);
                Assert.That(sensor.TryRepairBarricadeStep(bar, 0.60f), Is.True);
            }
            Assert.That(match.GetLocalLedger().BarricadeSpEarnedThisWave, Is.EqualTo(BalanceCatalog.BarricadeWaveSpCap));

            match.DamageBarricade(bar.SocketId);
            int planksBeforeCapRepair = match.GetBarricadePlanks(bar.SocketId);
            int spAtCap = match.GetLocalLedger().SignalPoints;
            Assert.That(sensor.TryRepairBarricadeStep(bar, 0.60f), Is.True, "Physical plank repair must continue after 150 SP wave cap.");
            Assert.That(match.GetBarricadePlanks(bar.SocketId), Is.EqualTo(planksBeforeCapRepair + 1));
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spAtCap));

            // 6. Verify NotifyZombieVaultStarted blocks repair during vault + 0.5s grace
            match.DamageBarricade(bar.SocketId);
            bar.NotifyZombieVaultStarted(0.40f);
            Assert.That(bar.IsZombieVaultingOrGrace, Is.True);
            Assert.That(bar.CanRepairNow(match), Is.False);
            Assert.That(sensor.TryRepairBarricadeStep(bar, 0.60f), Is.False);

            yield return new WaitForSeconds(0.95f);
            Assert.That(bar.IsZombieVaultingOrGrace, Is.False);
            Assert.That(bar.CanRepairNow(match), Is.True);
            Assert.That(sensor.TryRepairBarricadeStep(bar, 0.60f), Is.True);
        }

        [UnityTest]
        public IEnumerator WP02_PowerGridActivation_UnlocksPerksAndOverclock_IgnitesCyanFloodlights_AndBlackoutFlickers()
        {
            var flGo = Track(new GameObject("WP02_Floodlight"));
            var floodlight = flGo.AddComponent<Light>();
            floodlight.type = LightType.Spot;
            floodlight.intensity = 45f;
            floodlight.enabled = false;

            var powerBeacon = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            powerBeacon.name = "WP02_PowerBeacon";
            powerBeacon.SetActive(false);

            CoopZombieMatchController match = CreateMatchWithPlayer(
                "WP02",
                out CoopPlayerController player,
                out _,
                new[] { floodlight },
                powerBeacon);

            var genGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            var generator = genGo.AddComponent<CoopPowerGenerator>();

            var perkGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            var perkLightGo = new GameObject("PerkAccentLight");
            perkLightGo.transform.SetParent(perkGo.transform, false);
            var perkLight = perkLightGo.AddComponent<Light>();
            perkLight.type = LightType.Point;
            perkLight.enabled = false;
            var perkMachine = perkGo.AddComponent<CoopPerkMachine>();
            perkMachine.Configure(PerkType.VanguardRig);

            var benchGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            var benchLightGo = new GameObject("OverclockAccentLight");
            benchLightGo.transform.SetParent(benchGo.transform, false);
            var benchLight = benchLightGo.AddComponent<Light>();
            benchLight.type = LightType.Point;
            benchLight.enabled = false;
            var bench = benchGo.AddComponent<CoopOverclockBench>();

            yield return null;

            GrantFunds(match, sp: 10000);

            // Offline checks
            Assert.That(match.PowerGridOnline, Is.False);
            Assert.That(floodlight.enabled, Is.False);
            Assert.That(perkLight.enabled, Is.False);
            Assert.That(benchLight.enabled, Is.False);
            Assert.That(perkMachine.GetPrompt(match, player), Does.Contain("[REQUIRES FACILITY POWER]"));
            Assert.That(perkMachine.CanExecute(match, player), Is.False);
            Assert.That(perkMachine.TryInteract(match, player), Is.False);
            Assert.That(bench.GetPrompt(match, player), Does.Contain("[REQUIRES FACILITY POWER]"));
            Assert.That(bench.CanExecute(match, player), Is.False);
            Assert.That(bench.TryInteract(match, player), Is.False);

            // Activate Power Grid via CoopPowerGenerator (1500 SP)
            int spBefore = match.GetLocalLedger().SignalPoints;
            Assert.That(generator.TryInteract(match, player), Is.True);
            Assert.That(match.PowerGridOnline, Is.True);
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBefore - BalanceCatalog.GeneratorActivationCostSp));
            Assert.That(powerBeacon.activeSelf, Is.True);
            Assert.That(perkLight.enabled, Is.True);
            Assert.That(benchLight.enabled, Is.True);

            // Wait for floodlight ramp-up
            float waited = 0f;
            while (match.CurrentFloodlightIntensityScale < 0.99f && waited < 2.0f)
            {
                yield return null;
                waited += Time.deltaTime;
            }

            Assert.That(floodlight.enabled, Is.True);
            Assert.That(floodlight.intensity, Is.GreaterThan(20f));
            Assert.That(floodlight.color.b, Is.GreaterThan(floodlight.color.r), "Online floodlights must emit cold cyan tint.");
            Assert.That(perkMachine.CanExecute(match, player), Is.True);
            Assert.That(perkMachine.TryInteract(match, player), Is.True);
            Assert.That(bench.CanExecute(match, player), Is.True);
            Assert.That(bench.TryInteract(match, player), Is.True);
            Assert.That(player.OverclockOverlay.IsOpen, Is.True);
            player.OverclockOverlay.Close(restoreCursorLock: false);

            // Advance WaveDirector to Wave 4 Intermission so Wave 5 triggers BlackoutWave naturally
            while (match.CurrentWave < 4)
            {
                match.WaveDirector.BeginNextWave();
                while (match.WaveDirector.TrySpawnNext(out int eid, out _))
                    match.WaveDirector.RegisterZombieKilled(eid, out _);
            }

            float blackoutWait = 0f;
            while (!match.IsBlackoutActive && blackoutWait < 3.5f)
            {
                yield return null;
                blackoutWait += Time.deltaTime;
            }

            Assert.That(match.IsBlackoutActive, Is.True);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.BlackoutWave));
            Assert.That(match.CurrentFogDensityTarget, Is.EqualTo(0.032f).Within(0.0001f));

            // Wait for floodlights to dim down to 0.15f blackout scale, then observe flicker
            float dimWait = 0f;
            while (match.CurrentFloodlightIntensityScale > 0.16f && dimWait < 2.5f)
            {
                yield return null;
                dimWait += Time.deltaTime;
            }

            float flickerMin = float.MaxValue;
            float flickerMax = float.MinValue;
            float flickerElapsed = 0f;
            while (flickerElapsed < 0.45f)
            {
                yield return null;
                flickerElapsed += Time.deltaTime;
                flickerMin = Mathf.Min(flickerMin, floodlight.intensity);
                flickerMax = Mathf.Max(flickerMax, floodlight.intensity);
            }
            Assert.That(floodlight.intensity, Is.LessThan(15f), "Blackout floodlights must dim to 15% base scale.");
            Assert.That(flickerMax - flickerMin, Is.GreaterThan(0.05f), "Blackout floodlights must visibly flicker.");
        }

        [UnityTest]
        public IEnumerator WP03_AllSixFieldPerks_Enforce4SlotCap_AndApplyExactMathematicalModifiers()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP03", out CoopPlayerController player, out _);
            yield return null;

            GrantFunds(match, sp: 50000);
            Assert.That(match.TryActivatePower(), Is.True);

            // 1. VanguardRig: 175 HP + +75 boost
            Assert.That(player.MaxHealth, Is.EqualTo(100f));
            Assert.That(player.TrySwitchSlot(0), Is.True);
            Assert.That(match.TryBuyPerk(PerkType.VanguardRig), Is.True);
            Assert.That(player.MaxHealth, Is.EqualTo(175f));
            Assert.That(player.CurrentHealth, Is.EqualTo(175f));

            // 2. QuickHands: 0.60x reload, 0.228s swap, 0.57s repair
            Assert.That(match.TryBuyPerk(PerkType.QuickHands), Is.True);
            PlayerMatchLedger ledger = match.GetLocalLedger();
            Assert.That(CoopWeaponLoadout.GetEffectiveSwapSeconds(ledger), Is.EqualTo(0.228f).Within(0.001f));
            Assert.That(CoopWeaponLoadout.GetEffectiveBarricadeRepairSeconds(ledger), Is.EqualTo(0.57f).Within(0.001f));
            Assert.That(WeaponSlotState.ComputeReloadDuration(2.0f, false, true), Is.EqualTo(1.20f).Within(0.001f));

            // 3. FieldMedic: 2.0s revive + 3.0s regen delay at 20 HP/s
            Assert.That(match.TryBuyPerk(PerkType.FieldMedic), Is.True);
            Assert.That(CoopWeaponLoadout.GetEffectiveReviveSeconds(ledger), Is.EqualTo(2.0f).Within(0.001f));
            player.HealthController.ApplyZombieHit(40f, ZombieArchetype.Shambler, match.Catalog);
            player.HealthController.ClearBleed();
            Assert.That(player.CurrentHealth, Is.EqualTo(135f).Within(0.01f));
            player.HealthController.TickVitals(2.9f, true, true, false, out _);
            Assert.That(player.CurrentHealth, Is.EqualTo(135f).Within(0.01f), "Regen must wait 3.0s with FieldMedic.");
            player.HealthController.TickVitals(0.1f, true, true, false, out _); // reaches 3.0s -> +2 HP on boundary tick
            float hpAtBoundary = player.CurrentHealth;
            player.HealthController.TickVitals(0.5f, true, true, false, out _); // +0.5s at 20 HP/s = +10 HP
            Assert.That(player.CurrentHealth - hpAtBoundary, Is.EqualTo(10f).Within(0.1f));

            // 4. Overdrive: 1.12x move speed + 1.40x stamina regen
            Assert.That(match.TryBuyPerk(PerkType.Overdrive), Is.True);
            Assert.That(BalanceCatalog.OverdriveMoveSpeedMultiplier, Is.EqualTo(1.12f));
            var baseStam = new CoopStaminaDomain();
            var odStam = new CoopStaminaDomain();
            baseStam.TrySpend(50f);
            odStam.TrySpend(50f);
            baseStam.Tick(CoopStaminaDomain.RegenDelaySeconds, isSprinting: false, hasOverdrive: false);
            odStam.Tick(CoopStaminaDomain.RegenDelaySeconds, isSprinting: false, hasOverdrive: true);
            float baseBefore = baseStam.CurrentStamina;
            float odBefore = odStam.CurrentStamina;
            baseStam.Tick(0.5f, isSprinting: false, hasOverdrive: false);
            odStam.Tick(0.5f, isSprinting: false, hasOverdrive: true);
            float baseGain = baseStam.CurrentStamina - baseBefore;
            float odGain = odStam.CurrentStamina - odBefore;
            Assert.That(baseGain, Is.EqualTo(11.0f).Within(0.05f));
            Assert.That(odGain, Is.EqualTo(baseGain * 1.40f).Within(0.05f));

            // 5. 4-slot cap rejects 5th perk cleanly (PerkSlotsFull)
            Assert.That(ledger.ActivePerks.Count, Is.EqualTo(4));
            var capTx = match.Escrow.PurchasePerk(new CommandId(0, 999), match.LocalPlayerId, PerkType.HollowPoint);
            Assert.That(capTx.Status, Is.EqualTo(TransactionStatus.PerkSlotsFull));
            Assert.That(match.TryBuyPerk(PerkType.DeadEye), Is.False);
            Assert.That(ledger.ActivePerks.Count, Is.EqualTo(4));

            // 6. Test VanguardRig decay clamp on Downed
            match.Escrow.EnterDownedState(match.LocalPlayerId);
            match.Escrow.TickDownedState(match.LocalPlayerId, BalanceCatalog.DownedGraceBeforeDecaySeconds + BalanceCatalog.DownedPerkDecayIntervalSeconds * 4f + 0.5f);
            player.RefreshPerkStats();
            Assert.That(ledger.HasPerk(PerkType.VanguardRig), Is.False);
            Assert.That(player.MaxHealth, Is.EqualTo(100f));
            Assert.That(player.CurrentHealth, Is.LessThanOrEqualTo(100f));

            // 7. Fresh match to test HollowPoint & DeadEye exact modifiers in-world
            CoopZombieMatchController match2 = CreateMatchWithPlayer("WP03B", out CoopPlayerController player2, out _);
            yield return null;
            GrantFunds(match2, sp: 50000);
            Assert.That(match2.TryActivatePower(), Is.True);
            Assert.That(match2.TryBuyPerk(PerkType.HollowPoint), Is.True);
            Assert.That(match2.TryBuyPerk(PerkType.DeadEye), Is.True);

            PlayerMatchLedger ledger2 = match2.GetLocalLedger();
            int baseHeadDmg = player2.Loadout.GetEffectiveDamage(isHeadshot: true, ledger: null);
            int hpHeadDmg = player2.Loadout.GetEffectiveDamage(isHeadshot: true, ledger2);
            Assert.That(hpHeadDmg, Is.EqualTo(Mathf.RoundToInt(baseHeadDmg * 1.25f)).Within(1));
            Assert.That(BalanceCatalog.ComputeArmoredTorsoDamageMultiplier(false, true), Is.EqualTo(0.75f).Within(0.001f));

            WeaponBallisticsSpec m9 = match2.Catalog.GetBallistics(new WeaponId("wpn_m9_9mm"));
            Assert.That(m9.GetEffectiveAdsDurationSeconds(true), Is.EqualTo(m9.AdsDurationSeconds * 0.70f).Within(0.0001f));
            Assert.That(m9.GetEffectiveSpreadDegrees(false, true), Is.EqualTo(m9.HipfireSpreadDegrees * 0.65f).Within(0.0001f));

            // DeadEye weakpoint emission highlight during ADS
            var targetGo = Track(new GameObject("WP03B_Target"));
            targetGo.transform.position = new Vector3(0f, 0f, 8f);
            CoopZombieAgent target = targetGo.AddComponent<CoopZombieAgent>();
            target.Initialize(301, ZombieArchetype.Shambler, 200f, match2.Catalog.Zombies[ZombieArchetype.Shambler], match2, null, player2.transform, match2.ThemeCatalog);
            match2.RegisterDynamicAgent(target);
            match2.UpdateDeadEyeWeakpointHighlights(true);
            CoopZombieHitbox[] hbs = target.GetComponentsInChildren<CoopZombieHitbox>(true);
            Renderer headRenderer = null;
            for (int i = 0; i < hbs.Length; i++)
            {
                if (hbs[i] != null && hbs[i].Zone == HitZoneKind.Head)
                {
                    headRenderer = hbs[i].GetComponent<Renderer>();
                    break;
                }
            }
            Assert.That(headRenderer, Is.Not.Null);
            var block = new MaterialPropertyBlock();
            headRenderer.GetPropertyBlock(block);
            Color emissive = block.GetColor("_EmissionColor");
            Assert.That(emissive.r + emissive.g + emissive.b, Is.GreaterThan(0.5f), "DeadEye ADS must illuminate zombie Head weakpoint emission.");

            match2.UpdateDeadEyeWeakpointHighlights(false);
            headRenderer.GetPropertyBlock(block);
            Color cleared = block.GetColor("_EmissionColor");
            Assert.That(cleared.r + cleared.g + cleared.b, Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator WP04_OverclockBenchOverlay_T1ToT3AmmoScaling_ArmorPlates_FragMolotovDecoy_AndSoloSelfRevive()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP04", out CoopPlayerController player, out _);
            var benchGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            benchGo.transform.position = new Vector3(0f, 1.0f, 1.8f);
            var bench = benchGo.AddComponent<CoopOverclockBench>();
            yield return null;

            GrantFunds(match, sp: 30000, salvage: 2000);
            Assert.That(match.TryActivatePower(), Is.True);

            // Equip AR-556 Carbine (base 30 / 240)
            WeaponSpec arSpec = match.Catalog.Weapons[new WeaponId("wpn_ar556_carbine")];
            player.Loadout.EquipOrBuyWeapon(arSpec, out _);
            WeaponSlotState slot = player.Loadout.ActiveSlot;
            int baseBodyDmg = player.Loadout.GetEffectiveDamage(isHeadshot: false, match.GetLocalLedger());

            // Open Overlay
            Assert.That(bench.TryInteract(match, player), Is.True);
            CoopOverclockUiOverlay overlay = player.OverclockOverlay;
            Assert.That(overlay.IsOpen, Is.True);

            // T1 -> T2 -> T3 Overclock scaling
            Assert.That(overlay.TryUpgradeOverclock(), Is.True);
            Assert.That(slot.OverclockTier, Is.EqualTo(OverclockTier.Tier1));
            Assert.That(slot.EffectiveMagazineSize, Is.EqualTo(38));
            Assert.That(slot.EffectiveReserveCapacity, Is.EqualTo(300));
            Assert.That(player.Loadout.GetEffectiveDamage(false, match.GetLocalLedger()), Is.EqualTo(Mathf.RoundToInt(baseBodyDmg * 1.75f)));

            Assert.That(overlay.TryUpgradeOverclock(), Is.True);
            Assert.That(slot.OverclockTier, Is.EqualTo(OverclockTier.Tier2));
            Assert.That(slot.EffectiveMagazineSize, Is.EqualTo(45));
            Assert.That(slot.EffectiveReserveCapacity, Is.EqualTo(360));
            Assert.That(player.Loadout.GetEffectiveDamage(false, match.GetLocalLedger()), Is.EqualTo(Mathf.RoundToInt(baseBodyDmg * 2.50f)));
            WeaponBallisticsSpec arBallistics = match.Catalog.GetBallistics(arSpec.Id);
            Assert.That(arBallistics.GetEffectivePenetration(slot.OverclockTier), Is.EqualTo(arBallistics.PenetrationCount + 1));

            Assert.That(overlay.TryUpgradeOverclock(), Is.True);
            Assert.That(slot.OverclockTier, Is.EqualTo(OverclockTier.Tier3));
            Assert.That(slot.EffectiveMagazineSize, Is.EqualTo(53));
            Assert.That(slot.EffectiveReserveCapacity, Is.EqualTo(420));
            Assert.That(player.Loadout.GetEffectiveDamage(false, match.GetLocalLedger()), Is.EqualTo(Mathf.RoundToInt(baseBodyDmg * 3.50f)));

            // Armor Plates (50 Salvage -> 100 AP)
            Assert.That(player.CurrentArmor, Is.EqualTo(0f));
            Assert.That(overlay.TryBuyArmorPlates(), Is.True);
            Assert.That(player.CurrentArmor, Is.EqualTo(100f));

            // Switch Frag -> Molotov (50 Salvage -> 2x), launch Molotov, then craft Frag back (50 Salvage -> 2x)
            Assert.That(overlay.TryCraftLethal(LethalEquipmentType.Molotov), Is.True);
            Assert.That(player.LethalType, Is.EqualTo(LethalEquipmentType.Molotov));
            Assert.That(player.LethalCharges, Is.EqualTo(2));

            CoopZombieAgent mollyTarget = SpawnTestZombie("WP04_MollyShambler", new Vector3(0f, 0f, 1.5f), 402, ZombieArchetype.Shambler, 500f, match, player.transform);
            float hpBeforeLethal = player.CurrentHealth;
            Assert.That(match.TryThrowLethalEquipment(player, new Vector3(0f, 0.05f, 1.0f), Vector3.zero, out GameObject mollyGo), Is.True);
            var molly = mollyGo.GetComponent<CoopMolotovThrowable>();
            Assert.That(molly, Is.Not.Null);
            Assert.That(molly.HasShattered, Is.True);
            Assert.That(molly.PoolRemainingSeconds, Is.EqualTo(BalanceCatalog.MolotovDurationSeconds).Within(0.05f));
            for (int s = 0; s < 8; s++)
                molly.StepForTest(0.25f);
            Assert.That(mollyTarget.CurrentHealth, Is.LessThan(500f));
            Assert.That(player.CurrentHealth, Is.EqualTo(hpBeforeLethal), "Molotov fire pool must deal 0 friendly fire.");
            molly.ForceCancelAndRecycle();

            // Craft Frag (50 Salvage -> 2x) & launch Frag at Shambler (hits / creates Crawler with 0 friendly fire)
            Assert.That(overlay.TryCraftLethal(LethalEquipmentType.FragGrenade), Is.True);
            Assert.That(player.LethalType, Is.EqualTo(LethalEquipmentType.FragGrenade));
            Assert.That(player.LethalCharges, Is.EqualTo(2));

            CoopZombieAgent fragTarget = SpawnTestZombie("WP04_FragShambler", new Vector3(0f, 0f, 3.0f), 401, ZombieArchetype.Shambler, 500f, match, player.transform);
            Assert.That(match.TryThrowLethalEquipment(player, new Vector3(0f, 0.1f, 3.0f), Vector3.zero, out GameObject fragGo), Is.True);
            var frag = fragGo.GetComponent<CoopFragGrenadeThrowable>();
            Assert.That(frag, Is.Not.Null);
            for (int s = 0; s < 35; s++)
                frag.StepForTest(0.10f);
            Assert.That(frag.HasDetonated, Is.True);
            Assert.That(frag.LastBlastHitCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(fragTarget.CurrentHealth, Is.LessThan(500f));
            Assert.That(fragTarget.IsCrawler || fragTarget.IsDead, Is.True, "Frag grenade leg blast must convert high-HP Shambler into a Crawler.");
            Assert.That(player.CurrentHealth, Is.EqualTo(hpBeforeLethal), "Frag must deal 0 friendly fire.");

            // Craft Noise Decoy (75 Salvage)
            int decoysBefore = player.NoiseDecoyCharges;
            Assert.That(overlay.TryCraftNoiseDecoy(), Is.True);
            Assert.That(player.NoiseDecoyCharges, Is.EqualTo(decoysBefore + 1));

            // Buy Solo Self-Revive (150 Salvage, max 3)
            Assert.That(player.SelfReviveCharges, Is.EqualTo(1));
            Assert.That(overlay.TryBuySoloSelfRevive(), Is.True);
            Assert.That(overlay.TryBuySoloSelfRevive(), Is.True);
            Assert.That(player.SelfReviveCharges, Is.EqualTo(3));
            Assert.That(overlay.TryBuySoloSelfRevive(), Is.False);

            // Overlay auto-closes when moving > 3.0m away
            player.transform.position = bench.transform.position + new Vector3(0f, 0f, -3.5f);
            yield return null;
            Assert.That(overlay.IsOpen, Is.False, "Overclock overlay must auto-close when player moves > 3.0m away.");
        }

        [UnityTest]
        public IEnumerator WP05_FourSignalAmmoModProcs_IncendiarySpread_CryoShatter_ArcChainStun_AndArmorShredBossBonus()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP05", out CoopPlayerController player, out _);
            yield return null;

            CoopAmmoModProcessor processor = player.AmmoModProcessor;
            CoopVfxPoolManager vfxPool = player.GetComponent<CoopVfxPoolManager>();
            Assert.That(processor, Is.Not.Null);
            Assert.That(vfxPool, Is.Not.Null);

            // 1. Incendiary: burns primary + spreads to up to 2 adjacent zombies within 3.5m (excludes far zombie) + 10s ICD
            CoopZombieAgent firePrimary = SpawnTestZombie("WP05_FirePrimary", new Vector3(0f, 0f, 5f), 501, ZombieArchetype.Shambler, 400f, match, player.transform);
            CoopZombieAgent fireNearA = SpawnTestZombie("WP05_FireNearA", new Vector3(1.5f, 0f, 5f), 502, ZombieArchetype.Shambler, 400f, match, player.transform);
            CoopZombieAgent fireNearB = SpawnTestZombie("WP05_FireNearB", new Vector3(-2.0f, 0f, 5f), 503, ZombieArchetype.Shambler, 400f, match, player.transform);
            CoopZombieAgent fireFar = SpawnTestZombie("WP05_FireFar", new Vector3(6.0f, 0f, 5f), 504, ZombieArchetype.Shambler, 400f, match, player.transform);

            processor.SetForceNextProcForTest(true);
            processor.OnZombieHit(AmmoModType.Incendiary, firePrimary, 100f, now: 10.0f);
            Assert.That(processor.IncendiaryProcCount, Is.EqualTo(1));

            // ICD check: blocked at +5.0s even when forced
            processor.SetForceNextProcForTest(true);
            processor.OnZombieHit(AmmoModType.Incendiary, firePrimary, 100f, now: 15.0f);
            Assert.That(processor.IncendiaryProcCount, Is.EqualTo(1));

            yield return new WaitForSeconds(1.2f);
            Assert.That(firePrimary.CurrentHealth, Is.LessThan(400f));
            Assert.That(fireNearA.CurrentHealth, Is.LessThan(400f));
            Assert.That(fireNearB.CurrentHealth, Is.LessThan(400f));
            Assert.That(fireFar.CurrentHealth, Is.EqualTo(400f), "Zombie beyond 3.5m must not catch Incendiary spread.");

            // 2. CryoSlow: chills target (IsCryoSlowed == true, 0.5x speed, +15% follow-up shatter damage)
            CoopZombieAgent cryoTarget = SpawnTestZombie("WP05_CryoTarget", new Vector3(0f, 0f, 10f), 505, ZombieArchetype.Shambler, 500f, match, player.transform);
            float baseSpeed = cryoTarget.EffectiveMoveSpeedMeters;
            processor.SetForceNextProcForTest(true);
            processor.OnZombieHit(AmmoModType.CryoSlow, cryoTarget, 50f, now: 10.0f);
            Assert.That(processor.CryoSlowProcCount, Is.EqualTo(1));
            Assert.That(cryoTarget.IsCryoSlowed, Is.True);
            Assert.That(cryoTarget.EffectiveMoveSpeedMeters, Is.EqualTo(baseSpeed * 0.50f).Within(0.05f));

            cryoTarget.ApplyDamage(100, HitZoneKind.Torso, false, AmmoModType.None, player);
            Assert.That(cryoTarget.CurrentHealth, Is.EqualTo(500f - 115f).Within(1f), "CryoSlowed target must take +15% shatter bonus damage.");

            // 3. ArcChain: chains up to 3 targets within 6.5m, deals 85 bonus dmg, staggers non-boss & cancels Howler telegraph, spawns pooled arc beam
            CoopZombieAgent howler = SpawnTestZombie("WP05_Howler", new Vector3(0f, 0f, 16f), 506, ZombieArchetype.Howler, 500f, match, player.transform);
            CoopZombieAgent arcNear1 = SpawnTestZombie("WP05_Arc1", new Vector3(2f, 0f, 16f), 507, ZombieArchetype.Shambler, 500f, match, player.transform);
            CoopZombieAgent arcNear2 = SpawnTestZombie("WP05_Arc2", new Vector3(-2f, 0f, 16f), 508, ZombieArchetype.Shambler, 500f, match, player.transform);
            CoopZombieAgent arcNear3 = SpawnTestZombie("WP05_Arc3", new Vector3(0f, 0f, 18.5f), 509, ZombieArchetype.Shambler, 500f, match, player.transform);

            var howlerBehaviors = howler.GetComponent<CoopArchetypeBehaviors>();
            Assert.That(howlerBehaviors.HowlerAbility.BeginTelegraph(), Is.True);
            Assert.That(howlerBehaviors.IsTelegraphingHowler, Is.True);

            processor.SetForceNextProcForTest(true);
            processor.OnZombieHit(AmmoModType.ArcChain, howler, 50f, now: 10.0f);
            Assert.That(processor.ArcChainProcCount, Is.EqualTo(1));
            Assert.That(howlerBehaviors.IsTelegraphingHowler, Is.False, "ArcChain stun must cancel Howler scream telegraph.");
            Assert.That(howlerBehaviors.HowlerScreamsInterrupted, Is.GreaterThanOrEqualTo(1));
            Assert.That(howler.CurrentHealth, Is.EqualTo(500f - 85f).Within(1f));
            Assert.That(arcNear1.CurrentHealth, Is.EqualTo(500f - 85f).Within(1f));
            Assert.That(arcNear2.CurrentHealth, Is.EqualTo(500f - 85f).Within(1f));
            Assert.That(arcNear3.CurrentHealth, Is.EqualTo(500f - 85f).Within(1f));
            Assert.That(arcNear1.LocomotionPhase, Is.EqualTo(CoopZombieLocomotionPhase.Staggered));
            Assert.That(vfxPool.ActiveMuzzleTracers, Is.GreaterThanOrEqualTo(3), "ArcChain must spawn pooled arc beam VFX.");

            // 4. ArmorShred: permanently shatters ArmoredRiot vest + deals +40% bonus dmg to SignalHusk
            CoopZombieAgent riot = SpawnTestZombie("WP05_ArmoredRiot", new Vector3(4f, 0f, 12f), 510, ZombieArchetype.ArmoredRiot, 600f, match, player.transform);
            CoopZombieAgent husk = SpawnTestZombie("WP05_SignalHusk", new Vector3(-4f, 0f, 12f), 511, ZombieArchetype.SignalHusk, 1200f, match, player.transform);

            processor.SetForceNextProcForTest(true);
            processor.OnZombieHit(AmmoModType.ArmorShred, riot, 100f, now: 10.0f);
            Assert.That(riot.IsArmorPermanentlyShattered, Is.True);
            Assert.That(riot.IsArmoredTorsoHit(HitZoneKind.Torso, AmmoModType.None), Is.False);

            // Wait past 4s ICD (using timestamp 15.0f) and proc on SignalHusk
            processor.SetForceNextProcForTest(true);
            processor.OnZombieHit(AmmoModType.ArmorShred, husk, 100f, now: 15.0f);
            Assert.That(processor.ArmorShredProcCount, Is.EqualTo(2));
            Assert.That(husk.CurrentHealth, Is.EqualTo(1200f - 40f).Within(1f), "ArmorShred must deal +40% bonus damage to SignalHusk.");
        }

        [UnityTest]
        public IEnumerator WP06_Armor50PercentMitigation_TacticalBleeding_BandageHoldCure_SoloSelfReviveDisperse_AndZeroSteadyAlloc()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP06", out CoopPlayerController player, out Camera cam, addHud: true);
            yield return null;

            CoopPlayerHealthController health = player.HealthController;
            CoopInteractionSensor sensor = player.InteractionSensor;
            CoopOverclockUiOverlay overlay = player.OverclockOverlay;
            Assert.That(health, Is.Not.Null);

            // 1. 50% Armor mitigation & bleed suppression while AP > 0
            health.SetArmor(100f);
            ZombieHitResolution hit1 = health.ApplyZombieHit(30f, ZombieArchetype.Stalker, match.Catalog);
            Assert.That(hit1.ArmorAbsorbed, Is.EqualTo(15f).Within(0.01f));
            Assert.That(hit1.HealthDamage, Is.EqualTo(15f).Within(0.01f));
            Assert.That(health.CurrentArmor, Is.EqualTo(85f).Within(0.01f));
            Assert.That(health.CurrentHealth, Is.EqualTo(85f).Within(0.01f));
            Assert.That(health.IsBleeding, Is.False, "Armor > 0 must suppress Tactical Bleeding.");

            // 2. ArmorBreak cue at 0 AP
            health.SetArmor(20f);
            ZombieHitResolution hit2 = health.ApplyZombieHit(40f, ZombieArchetype.Shambler, match.Catalog);
            Assert.That(hit2.ArmorBroke, Is.True);
            Assert.That(health.CurrentArmor, Is.EqualTo(0f));

            // 3. Bleed -2 HP/s halts natural regen & Bandage [H] 1.5s hold
            health.RegenerateHealth(100f);
            health.ApplyBleed();
            Assert.That(health.IsBleeding, Is.True);

            float hpBeforeBleed = health.CurrentHealth;
            health.TickVitals(5.0f, false, false, false, out bool downedByBleed);
            Assert.That(downedByBleed, Is.False);
            Assert.That(health.CurrentHealth, Is.EqualTo(hpBeforeBleed - 10f).Within(0.05f), "Bleed must drain 2 HP/s and block natural regen.");

            // Start bandage (0.5x move speed) + resilient to non-lethal hit
            health.TickBandage(0.60f, holdBandage: true, isSprinting: false, isDownedOrDead: false, out bool completed);
            Assert.That(completed, Is.False);
            Assert.That(health.IsBandaging, Is.True);
            Assert.That(health.MoveSpeedMultiplier, Is.EqualTo(0.50f).Within(0.001f));

            ZombieHitResolution nonLethal = health.ApplyZombieHit(10f, ZombieArchetype.Shambler, match.Catalog);
            Assert.That(nonLethal.EnteredDowned, Is.False);
            Assert.That(health.IsBandaging, Is.True, "Non-lethal hit must NOT interrupt active Bandage.");

            // Sprint cancels bandage
            health.TickBandage(0.10f, holdBandage: true, isSprinting: true, isDownedOrDead: false, out completed);
            Assert.That(health.IsBandaging, Is.False);
            Assert.That(health.BandageProgress01, Is.EqualTo(0f));

            // Full 1.5s hold cures bleed
            health.TickBandage(1.55f, holdBandage: true, isSprinting: false, isDownedOrDead: false, out completed);
            Assert.That(completed, Is.True);
            Assert.That(health.IsBleeding, Is.False);
            Assert.That(health.MoveSpeedMultiplier, Is.EqualTo(1.0f));

            // 4. Solo Self-Revive zombie dispersion (6m) & 0-charge immediate SquadWipe
            CoopZombieAgent nearbyZombie = SpawnTestZombie("WP06_Nearby", player.transform.position + new Vector3(0f, 0f, 3.5f), 601, ZombieArchetype.Shambler, 300f, match, player.transform);
            Assert.That(player.SelfReviveCharges, Is.EqualTo(1));
            match.NotifyPlayerDamaged(500, Vector3.zero, ZombieArchetype.Shambler);
            Assert.That(match.GetLocalLedger().IsDowned, Is.True);
            Assert.That(nearbyZombie.LocomotionPhase, Is.EqualTo(CoopZombieLocomotionPhase.Staggered), "Solo Self-Revive entry must disperse zombies within 6m.");

            Assert.That(match.TrySelfRevive(), Is.True);
            Assert.That(match.GetLocalLedger().IsDowned, Is.False);
            Assert.That(player.SelfReviveCharges, Is.EqualTo(0));
            Assert.That(health.IsInvulnerable, Is.True);

            // Expire post-revive invulnerability & verify 0-charge lethal hit triggers immediate SquadWipe
            health.TickVitals(BalanceCatalog.PostReviveInvulnerabilitySeconds + 0.1f, false, false, false, out _);
            Assert.That(health.IsInvulnerable, Is.False);
            match.NotifyPlayerDamaged(500, Vector3.zero, ZombieArchetype.Shambler);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.SquadWipe));

            // 5. Steady-state GC allocation == 0 bytes across CoopInteractionSensor, CoopPlayerHealthController, CoopOverclockUiOverlay, CoopZombiesHud
            CoopZombieMatchController gcMatch = CreateMatchWithPlayer("WP06_GC", out CoopPlayerController gcPlayer, out Camera gcCam, addHud: true);
            yield return null;
            GrantFunds(gcMatch, sp: 5000, salvage: 500);
            gcMatch.TryActivatePower();
            var gcBenchGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            gcBenchGo.transform.position = gcPlayer.transform.position + new Vector3(0f, 0.5f, 1.5f);
            var gcBench = gcBenchGo.AddComponent<CoopOverclockBench>();
            Physics.SyncTransforms();

            CoopInteractionSensor gcSensor = gcPlayer.InteractionSensor;
            CoopPlayerHealthController gcHealth = gcPlayer.HealthController;
            CoopOverclockUiOverlay gcOverlay = gcPlayer.OverclockOverlay;
            CoopZombiesHud gcHud = gcMatch.GetComponent<CoopZombiesHud>();
            Assert.That(gcHud, Is.Not.Null);

            // Warmup all steady-state paths (including overlay open & closed)
            gcOverlay.Open(gcBench, gcMatch, gcPlayer);
            for (int w = 0; w < 6; w++)
            {
                gcSensor.TickProbe(gcCam.transform, 1f / 60f, allowInputExecution: false);
                gcHealth.TickVitals(1f / 60f, false, false, false, out _);
                gcHealth.TickBandage(1f / 60f, false, false, false, out _);
                yield return null;
            }
            gcOverlay.Close(restoreCursorLock: false);
            for (int w = 0; w < 4; w++)
            {
                gcSensor.TickProbe(gcCam.transform, 1f / 60f, allowInputExecution: false);
                gcHealth.TickVitals(1f / 60f, false, false, false, out _);
                gcHealth.TickBandage(1f / 60f, false, false, false, out _);
                yield return null;
            }

            long beforeGc = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 30; f++)
            {
                gcSensor.TickProbe(gcCam.transform, 1f / 60f, allowInputExecution: false);
                gcHealth.TickVitals(1f / 60f, false, false, false, out _);
                gcHealth.TickBandage(1f / 60f, false, false, false, out _);
            }
            long afterDirectGc = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterDirectGc - beforeGc, Is.EqualTo(0L),
                $"Steady-state CoopInteractionSensor + CoopPlayerHealthController allocated {afterDirectGc - beforeGc} B.");

            // Also verify steady-state frames with HUD + Overlay closed & open allocate 0 B in Update/Render
            yield return null;
            long frameBeforeClosed = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 10; f++)
                yield return null;
            long frameAfterClosed = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(frameAfterClosed - frameBeforeClosed, Is.EqualTo(0L),
                $"Steady-state frame loop (Overlay closed + HUD) allocated {frameAfterClosed - frameBeforeClosed} B.");

            gcOverlay.Open(gcBench, gcMatch, gcPlayer);
            yield return null;
            yield return null;
            long frameBeforeOpen = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 10; f++)
                yield return null;
            long frameAfterOpen = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(frameAfterOpen - frameBeforeOpen, Is.EqualTo(0L),
                $"Steady-state frame loop (Overlay open + HUD) allocated {frameAfterOpen - frameBeforeOpen} B.");
        }

        [UnityTest]
        public IEnumerator WP07_AshCreekSceneIntegration_AllS017StationsAndComponentsBoundCleanly()
        {
#if !UNITY_EDITOR
            Assert.Ignore("Arena scene PlayMode loading uses EditorSceneManager in UNITY_EDITOR.");
            yield break;
#else
            var loadOp = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            while (!loadOp.isDone)
                yield return null;

            yield return null;
            yield return null;

            Scene active = SceneManager.GetActiveScene();
            Assert.That(CountMissingScriptBehaviours(active), Is.EqualTo(0));

            CoopZombieMatchController match = UnityEngine.Object.FindAnyObjectByType<CoopZombieMatchController>();
            CoopPlayerController player = UnityEngine.Object.FindAnyObjectByType<CoopPlayerController>();
            CoopPowerGenerator generator = UnityEngine.Object.FindAnyObjectByType<CoopPowerGenerator>();
            CoopOverclockBench bench = UnityEngine.Object.FindAnyObjectByType<CoopOverclockBench>();
            CoopPerkMachine[] perks = UnityEngine.Object.FindObjectsByType<CoopPerkMachine>();
            CoopBarricadeWindow[] windows = UnityEngine.Object.FindObjectsByType<CoopBarricadeWindow>();

            Assert.That(match, Is.Not.Null);
            Assert.That(match.ThemeCatalog, Is.Not.Null);
            Assert.That(match.ThemeCatalog.FragGrenadePrefab, Is.Not.Null, "FragGrenadePrefab must be bound in CoopPolygonThemeCatalog.");
            Assert.That(match.ThemeCatalog.MolotovPrefab, Is.Not.Null, "MolotovPrefab must be bound in CoopPolygonThemeCatalog.");
            Assert.That(match.ThemeCatalog.ArmorPlatePickupPrefab, Is.Not.Null, "ArmorPlatePickupPrefab must be bound in CoopPolygonThemeCatalog.");

            Assert.That(player, Is.Not.Null);
            Assert.That(player.GetComponent<CoopPlayerHealthController>(), Is.Not.Null);
            Assert.That(player.GetComponent<CoopAmmoModProcessor>(), Is.Not.Null);
            Assert.That(player.GetComponent<CoopInteractionSensor>(), Is.Not.Null);
            Assert.That(player.GetComponent<CoopOverclockUiOverlay>(), Is.Not.Null);
            Assert.That(player.HealthController, Is.Not.Null);
            Assert.That(player.AmmoModProcessor, Is.Not.Null);
            Assert.That(player.InteractionSensor, Is.Not.Null);
            Assert.That(player.OverclockOverlay, Is.Not.Null);

            Assert.That(generator, Is.Not.Null);
            Assert.That(bench, Is.Not.Null);
            Light benchLight = bench.GetComponentInChildren<Light>(true);
            Assert.That(benchLight, Is.Not.Null, "OverclockBench must have a Point Light child.");
            Assert.That(benchLight.type, Is.EqualTo(LightType.Point));
            Assert.That(benchLight.enabled, Is.False, "OverclockBench Point Light must start disabled before Power On.");

            Assert.That(perks.Length, Is.EqualTo(6), "Ash Creek must have all 6 Perk Machines.");
            var seenPerkMask = 0;
            for (int i = 0; i < perks.Length; i++)
            {
                seenPerkMask |= 1 << (int)perks[i].PerkType;
                Light perkLight = perks[i].GetComponentInChildren<Light>(true);
                Assert.That(perkLight, Is.Not.Null, $"PerkMachine {perks[i].name} must have a Point Light child.");
                Assert.That(perkLight.type, Is.EqualTo(LightType.Point));
                Assert.That(perkLight.enabled, Is.False, $"PerkMachine {perks[i].name} Point Light must start disabled.");
            }
            Assert.That(seenPerkMask, Is.EqualTo((1 << 6) - 1), "All 6 distinct PerkTypes must be present.");
            Assert.That(windows.Length, Is.EqualTo(8), "Ash Creek must have 8 Barricade Windows.");

            // Activate Power Grid in Ash Creek and confirm all 6 Perk Machines + Overclock Bench illuminate
            GrantFunds(match, sp: 5000);
            Assert.That(generator.TryInteract(match, player), Is.True);
            Assert.That(match.PowerGridOnline, Is.True);
            Assert.That(benchLight.enabled, Is.True, "Power Grid activation must enable OverclockBench Point Light.");
            for (int i = 0; i < perks.Length; i++)
            {
                Light perkLight = perks[i].GetComponentInChildren<Light>(true);
                Assert.That(perkLight.enabled, Is.True, $"Power Grid activation must enable {perks[i].name} Point Light.");
            }

            LogAssert.NoUnexpectedReceived();
#endif
        }

        [UnityTest]
        public IEnumerator WP08_PostAuditRegressions_OverlayClosestPoint_CryoSingleTickIcd_LethalProcs_AndBleedoutPause()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP08", out CoopPlayerController player, out Camera cam);
            yield return null;

            GrantFunds(match, sp: 15000, salvage: 500);
            match.TryActivatePower();

            // 1. S1-2: Wide workbench collider where center distance > 3.0m (3.4m) while ClosestPoint <= 2.65m
            var wideBenchGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wideBenchGo.name = "WP08_WideBench";
            wideBenchGo.transform.position = new Vector3(0f, 0.65f, 3.4f);
            wideBenchGo.transform.localScale = new Vector3(2.2f, 1.3f, 2.0f); // near edge at z = 2.4m
            var wideBench = wideBenchGo.AddComponent<CoopOverclockBench>();
            Physics.SyncTransforms();

            CoopOverclockUiOverlay overlay = player.OverclockOverlay;
            Assert.That(overlay.Open(wideBench, match, player), Is.True);
            yield return null;
            yield return null;
            Assert.That(overlay.IsOpen, Is.True, "Overlay must remain open when collider ClosestPoint is <= 3.0m even if center exceeds 3.0m.");

            player.transform.position = new Vector3(0f, 1.0f, -2.0f);
            yield return null;
            Assert.That(overlay.IsOpen, Is.False, "Overlay must auto-close once player moves beyond ClosestPoint > 3.0m.");
            Assert.That(overlay.LastClosedFrame, Is.GreaterThanOrEqualTo(0), "LastClosedFrame must be recorded to guard same-frame Esc races.");

            // 2. S1-4 & S1-3: CryoSlow single-tick duration (remains chilled at 2.3s, not halved to ~2.0s) & ICD gate on shots
            player.transform.position = new Vector3(0f, 1.0f, 0f);
            CoopZombieAgent cryoTarget = SpawnTestZombie("WP08_Cryo", new Vector3(0f, 0f, 6f), 801, ZombieArchetype.Shambler, 400f, match, player.transform);
            CoopAmmoModProcessor processor = player.AmmoModProcessor;
            processor.ResetSession();
            processor.SetForceNextProcForTest(true);
            processor.OnZombieHit(AmmoModType.CryoSlow, cryoTarget, 40f, now: 10.0f);
            Assert.That(cryoTarget.IsCryoSlowed, Is.True);

            yield return new WaitForSeconds(2.3f);
            Assert.That(cryoTarget.IsCryoSlowed, Is.True, "CryoSlow must NOT double-tick away inside ~2.0s; 4.0s duration stays active past 2.3s.");

            yield return new WaitForSeconds(2.0f);
            Assert.That(cryoTarget.IsCryoSlowed, Is.False, "CryoSlow must expire cleanly after total >4.0s elapsed.");

            // Put CryoSlow on ICD via an active proc at current time, then fire live CryoSlow shot -> must NOT bypass ICD
            processor.SetForceNextProcForTest(true);
            processor.OnZombieHit(AmmoModType.CryoSlow, cryoTarget, 40f, now: Time.time);

            CoopZombieAgent cryoIcdTarget = SpawnTestZombie("WP08_CryoIcd", new Vector3(-1.5f, 0f, 5.5f), 804, ZombieArchetype.Shambler, 400f, match, player.transform);
            Assert.That(cryoIcdTarget.IsCryoSlowed, Is.False);

            var adapter = player.GetComponent<WeaponRuntimeAdapter>();
            adapter.BindLoadout(player.Loadout, match.Catalog, match.GetLocalLedger(), player);
            adapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.CryoSlow, 0);
            processor.SetForceNextProcForTest(true); // even with forced next roll, 6s ICD blocks CryoSlow
            Vector3 cryoCenter = cryoIcdTarget.BodyWorldCenter;
            bool cryoFired = adapter.TryFire(1u, new Vector3(cryoCenter.x, cryoCenter.y, 0f), Vector3.forward, out _);
            yield return null;
            Assert.That(cryoFired, Is.True);
            Assert.That(cryoIcdTarget.IsCryoSlowed, Is.False, "Live CryoSlow shot during 6s ICD must NOT apply chill directly.");

            // 3. S2-1: Lethal shot with Incendiary still procs spread to nearby neighbor
            CoopZombieAgent fragTarget = SpawnTestZombie("WP08_LowHp", new Vector3(1.5f, 0f, 5f), 802, ZombieArchetype.Shambler, 15f, match, player.transform);
            CoopZombieAgent neighbor = SpawnTestZombie("WP08_Neighbor", new Vector3(2.5f, 0f, 5f), 803, ZombieArchetype.Shambler, 200f, match, player.transform);
            adapter.TickDriver(0.5f, false);
            adapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.Incendiary, 0);
            processor.SetForceNextProcForTest(true);
            int beforeIncendiary = processor.IncendiaryProcCount;
            Vector3 lowCenter = fragTarget.BodyWorldCenter;
            bool lethalFired = adapter.TryFire(2u, new Vector3(lowCenter.x, lowCenter.y, 0f), Vector3.forward, out _);
            yield return null;
            Assert.That(lethalFired, Is.True);
            Assert.That(fragTarget.IsDead, Is.True);
            Assert.That(processor.IncendiaryProcCount, Is.EqualTo(beforeIncendiary + 1), "Lethal primary shot must still trigger AmmoModProcessor.");
            Assert.That(neighbor.IsBurning, Is.True, "Lethal Incendiary proc must spread burn to adjacent alive zombie.");

            // 4. S1-5: Domain downed bleedout pauses during active revive
            match.Escrow.EnterDownedState(match.LocalPlayerId);
            match.Escrow.TickDownedState(match.LocalPlayerId, 12f, isBeingRevived: true);
            Assert.That(match.GetLocalLedger().DownedElapsedSeconds, Is.EqualTo(0f).Within(0.001f));
        }
    }
}
