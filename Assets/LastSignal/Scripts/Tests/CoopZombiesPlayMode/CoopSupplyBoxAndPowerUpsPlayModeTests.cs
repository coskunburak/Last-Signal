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
    public sealed class CoopSupplyBoxAndPowerUpsPlayModeTests
    {
        private static int _sceneSeq;
        private static int _grantCmdSeq = 90000;

        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();
        private readonly List<NavMeshSurface> _surfaces = new List<NavMeshSurface>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            NavMesh.RemoveAllNavMeshData();
            Scene isolated = SceneManager.CreateScene($"S018_SupplyBox_Isolated_{++_sceneSeq}");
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

        private GameObject CreateNavMeshFloor(string name, Vector3 center, Vector3 scale)
        {
            var envRoot = Track(new GameObject(name + "_NavRoot"));
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = name + "_Floor";
            floor.transform.SetParent(envRoot.transform, false);
            floor.transform.position = center;
            floor.transform.localScale = scale;
            Physics.SyncTransforms();

            var surface = envRoot.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.BuildNavMesh();
            _surfaces.Add(surface);

            return envRoot;
        }

        private CoopZombieMatchController CreateMatchWithPlayer(
            string prefix,
            out CoopPlayerController player,
            out Camera cam,
            bool addHud = false)
        {
            var matchGo = Track(new GameObject(prefix + "_Match"));
            var match = matchGo.AddComponent<CoopZombieMatchController>();
            var powerUpMgr = matchGo.AddComponent<CoopPowerUpManager>();

            var playerGo = Track(new GameObject(prefix + "_Player"));
            playerGo.transform.position = new Vector3(0f, 1.0f, 0f);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            cam = camGo.AddComponent<Camera>();

            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
                camGo.AddComponent<AudioListener>();

            var flashGo = new GameObject("PlayerFlashlight");
            flashGo.transform.SetParent(camGo.transform, false);
            var flashlight = flashGo.AddComponent<Light>();
            flashlight.type = LightType.Spot;
            flashlight.enabled = true;

            playerGo.AddComponent<CoopPlayerHealthController>();
            playerGo.AddComponent<CoopAmmoModProcessor>();
            playerGo.AddComponent<CoopOverclockUiOverlay>();
            playerGo.AddComponent<CoopInteractionSensor>();
            CoopPolygonThemeCatalog themeCatalog = CreateRuntimeThemeCatalog();
            playerGo.AddComponent<CoopVfxPoolManager>().Initialize(themeCatalog);
            playerGo.AddComponent<WeaponRuntimeAdapter>();

            player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, flashlight, null);

            if (addHud)
            {
                var hitmarker = matchGo.AddComponent<CoopHitmarkerPresenter>();
                player.ConfigureHitmarkerPresenter(hitmarker);
                var hud = matchGo.AddComponent<CoopZombiesHud>();
                hud.ConfigureReferences(match, player, hitmarker);
            }

            match.ConfigureSceneReferences(themeCatalog, Array.Empty<Light>(), null, player);
            powerUpMgr.Initialize(match, themeCatalog, seed: 2026);
            return match;
        }

        private CoopZombieAgent SpawnTestZombie(
            string name,
            Vector3 position,
            int entityId,
            ZombieArchetype archetype,
            float maxHp,
            CoopZombieMatchController match,
            Transform targetPlayer,
            CoopBarricadeWindow barricade = null)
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
            agent.Initialize(entityId, archetype, maxHp, spec, match, barricade, targetPlayer, match.ThemeCatalog);
            match.RegisterDynamicAgent(agent);
            return agent;
        }

        private static void GrantFunds(CoopZombieMatchController match, int sp, int salvage = 0)
        {
            int steps = Mathf.CeilToInt(sp / 500f);
            for (int i = 0; i < steps; i++)
                match.Escrow.AwardCombatAction(new CommandId(0, ++_grantCmdSeq), match.LocalPlayerId, CombatRewardType.RelayQuestStep, false);
            if (salvage > 0)
                match.Escrow.GrantSalvage(match.LocalPlayerId, salvage);
        }

        private static CoopPowerUpPickup FindActiveOrb(CoopPowerUpManager mgr, PowerUpType type)
        {
            CoopPowerUpPickup[] orbs = mgr.GetComponentsInChildren<CoopPowerUpPickup>(includeInactive: false);
            for (int i = 0; i < orbs.Length; i++)
            {
                if (orbs[i] != null && orbs[i].IsActiveInPool && orbs[i].PowerUpType == type)
                    return orbs[i];
            }
            return null;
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
        public IEnumerator WP01_AllFivePowerUpOrbs_ExecuteEffects_AndGuardDoublePickup()
        {
            CreateNavMeshFloor("WP01", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            CoopZombieMatchController match = CreateMatchWithPlayer("WP01", out CoopPlayerController player, out _);

            var barGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            barGo.name = "WP01_Barricade";
            barGo.transform.position = new Vector3(0f, 1.2f, 14f);
            var bar = barGo.AddComponent<CoopBarricadeWindow>();
            var planks = new GameObject[BalanceCatalog.MaxBarricadePlanks];
            for (int i = 0; i < planks.Length; i++)
            {
                planks[i] = new GameObject($"Plank_{i}");
                planks[i].transform.SetParent(barGo.transform, false);
            }
            var ext = new GameObject("Ext").transform;
            ext.SetParent(barGo.transform, false);
            ext.position = new Vector3(0f, 0f, 15.6f);
            var intr = new GameObject("Intr").transform;
            intr.SetParent(barGo.transform, false);
            intr.position = new Vector3(0f, 0f, 12.4f);
            bar.Configure("wp01_win", "courtyard", ext, intr, planks);
            match.RegisterDynamicBarricade(bar);

            var trapSwitchGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            trapSwitchGo.name = "WP01_TrapSwitch";
            trapSwitchGo.transform.position = new Vector3(6f, 1f, 6f);
            var hazardCenter = new GameObject("WP01_HazardCenter").transform;
            hazardCenter.SetParent(trapSwitchGo.transform, false);
            hazardCenter.position = new Vector3(8f, 1f, 8f);
            var trap = trapSwitchGo.AddComponent<CoopArenaTrapInteractable>();
            trap.Configure("Electric Fence", new Vector3(2.8f, 1.5f, 1.2f), hazardCenter);

            yield return null;

            GrantFunds(match, sp: 15000, salvage: 500);
            Assert.That(match.TryActivatePower(), Is.True);

            CoopPowerUpManager mgr = match.PowerUpManager;
            Assert.That(mgr, Is.Not.Null);

            // 1. MaxAmmo: drains weapon mag/reserve and lethal/decoy charges, then refills completely
            WeaponSlotState activeSlot = player.Loadout.ActiveSlot;
            int fullMag = activeSlot.AmmoInMag;
            int fullReserve = activeSlot.ReserveAmmo;
            Assert.That(player.Loadout.TryConsumeRound(), Is.True);
            Assert.That(player.Loadout.TryConsumeRound(), Is.True);
            match.Escrow.TryConsumeNoiseDecoy(new CommandId(0, ++_grantCmdSeq), match.LocalPlayerId);
            match.Escrow.TryConsumeLethalEquipment(new CommandId(0, ++_grantCmdSeq), match.LocalPlayerId, out _);

            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(4f, 0f, 4f), PowerUpType.MaxAmmo, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup maxAmmoOrb = FindActiveOrb(mgr, PowerUpType.MaxAmmo);
            Assert.That(maxAmmoOrb, Is.Not.Null);
            Assert.That(maxAmmoOrb.TryInteract(match, player), Is.True);
            Assert.That(maxAmmoOrb.TryInteract(match, player), Is.False, "Double-touch on consumed MaxAmmo orb must be guarded.");
            Assert.That(activeSlot.AmmoInMag, Is.EqualTo(fullMag));
            Assert.That(activeSlot.ReserveAmmo, Is.EqualTo(fullReserve));
            Assert.That(match.GetLocalLedger().NoiseDecoyCharges, Is.EqualTo(BalanceCatalog.NoiseDecoyMaxCharges));
            Assert.That(match.GetLocalLedger().LethalCharges, Is.EqualTo(BalanceCatalog.LethalMaxCharges));

            // 2. Carpenter: repairs all barricades to 6/6 and awards +200 SP (tested before DoubleSignal)
            match.DamageBarricade(bar.SocketId);
            match.DamageBarricade(bar.SocketId);
            match.DamageBarricade(bar.SocketId);
            Assert.That(match.GetBarricadePlanks(bar.SocketId), Is.EqualTo(3));
            int spBeforeCarpenter = match.GetLocalLedger().SignalPoints;

            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(4f, 0f, 4f), PowerUpType.Carpenter, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup carpOrb = FindActiveOrb(mgr, PowerUpType.Carpenter);
            Assert.That(carpOrb, Is.Not.Null);
            Assert.That(carpOrb.TryInteract(match, player), Is.True);
            Assert.That(match.GetBarricadePlanks(bar.SocketId), Is.EqualTo(BalanceCatalog.MaxBarricadePlanks));
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBeforeCarpenter + BalanceCatalog.CarpenterRewardSp));

            // 3. DoubleSignal: 2x SP + refresh without 4x stacking
            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(4f, 0f, 4f), PowerUpType.DoubleSignal, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup dsOrb1 = FindActiveOrb(mgr, PowerUpType.DoubleSignal);
            Assert.That(dsOrb1, Is.Not.Null);
            Assert.That(dsOrb1.TryInteract(match, player), Is.True);
            Assert.That(mgr.IsDoubleSignalActive, Is.True);
            Assert.That(mgr.GetRemainingSeconds(PowerUpType.DoubleSignal), Is.GreaterThan(28.5f));

            yield return new WaitForSeconds(0.25f);
            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(4f, 0f, 4f), PowerUpType.DoubleSignal, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup dsOrb2 = FindActiveOrb(mgr, PowerUpType.DoubleSignal);
            Assert.That(dsOrb2.TryInteract(match, player), Is.True);
            Assert.That(mgr.GetRemainingSeconds(PowerUpType.DoubleSignal), Is.GreaterThan(29.5f), "Second DoubleSignal must refresh duration.");

            int spBeforeKill = match.GetLocalLedger().SignalPoints;
            CoopZombieAgent dsTarget = SpawnTestZombie("WP01_DoubleSignalTarget", new Vector3(-4f, 0f, 4f), 101, ZombieArchetype.Shambler, 100f, match, player.transform);
            Assert.That(dsTarget.ApplyDamage(150, HitZoneKind.Head, isHeadshot: true, AmmoModType.None, player), Is.True);
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBeforeKill + BalanceCatalog.HeadshotKillSpReward * 2),
                "DoubleSignal must grant exact 2x SP (never 4x stack on refresh).");

            // 4. InstaDismember: 1-hit dismember on non-boss + 2.5x on SignalHusk
            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(4f, 0f, 4f), PowerUpType.InstaDismember, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup instaOrb = FindActiveOrb(mgr, PowerUpType.InstaDismember);
            Assert.That(instaOrb.TryInteract(match, player), Is.True);
            Assert.That(mgr.IsInstaDismemberActive, Is.True);

            CoopZombieAgent riot = SpawnTestZombie("WP01_Riot", new Vector3(-6f, 0f, 4f), 102, ZombieArchetype.ArmoredRiot, 1000f, match, player.transform);
            Assert.That(riot.ApplyDamage(1, HitZoneKind.Torso, isHeadshot: false, AmmoModType.None, player), Is.True,
                "InstaDismember must 1-hit kill/dismember non-boss ArmoredRiot even on 1-damage torso hit.");
            Assert.That(riot.WasHeadPopped || riot.DismemberMask != 0, Is.True);

            CoopZombieAgent husk = SpawnTestZombie("WP01_Husk", new Vector3(-8f, 0f, 4f), 103, ZombieArchetype.SignalHusk, 1000f, match, player.transform);
            Assert.That(husk.ApplyDamage(100, HitZoneKind.Torso, isHeadshot: false, AmmoModType.None, player), Is.False,
                "InstaDismember must not 1-hit kill SignalHusk boss.");
            Assert.That(husk.CurrentHealth, Is.EqualTo(1000f - 100f * BalanceCatalog.InstaDismemberBossDamageMultiplier).Within(0.1f),
                "InstaDismember must deal exact 2.5x damage on SignalHusk.");
            UnityEngine.Object.DestroyImmediate(husk.gameObject);

            // 5. PowerSurge: clears trap cooldown, grants 0 SP trap activation, and +100% stamina regen
            trap.BeginActive();
            Time.timeScale = 12f;
            float activeWait = 0f;
            while (trap.State == ArenaTrapState.Active && activeWait < 2.5f)
            {
                for (int i = match.ActiveAgents.Count - 1; i >= 0; i--)
                {
                    if (match.ActiveAgents[i] != null)
                        UnityEngine.Object.DestroyImmediate(match.ActiveAgents[i].gameObject);
                }
                yield return null;
                activeWait += Time.unscaledDeltaTime;
            }
            Time.timeScale = 1f;
            Assert.That(trap.State, Is.EqualTo(ArenaTrapState.Cooldown));

            player.Stamina.Restore(20f);
            float regenBefore = player.Stamina.CurrentStamina;
            player.Stamina.Tick(0.5f, isSprinting: false, hasOverdrive: false, hasPowerSurge: false);
            float normalGain = player.Stamina.CurrentStamina - regenBefore;

            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(4f, 0f, 4f), PowerUpType.PowerSurge, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup surgeOrb = FindActiveOrb(mgr, PowerUpType.PowerSurge);
            Assert.That(surgeOrb.TryInteract(match, player), Is.True);
            Assert.That(mgr.IsPowerSurgeActive, Is.True);
            Assert.That(trap.State, Is.EqualTo(ArenaTrapState.Idle), "PowerSurge must clear trap cooldown immediately.");

            int spBeforeFreeTrap = match.GetLocalLedger().SignalPoints;
            Assert.That(trap.TryInteract(match, player), Is.True);
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBeforeFreeTrap), "PowerSurge must make trap activation cost 0 SP.");
            Assert.That(trap.State, Is.EqualTo(ArenaTrapState.Active));

            player.Stamina.Restore(20f);
            player.Stamina.Tick(0.5f, isSprinting: false, hasOverdrive: false, hasPowerSurge: true);
            float surgeGain = player.Stamina.CurrentStamina - 20f;
            Assert.That(surgeGain, Is.EqualTo(normalGain * 2.0f).Within(0.05f), "PowerSurge must double (+100%) stamina regen.");

            // S2-1 regression: if ElectricFenceTrap finishes Active while PowerSurge is active, it returns straight to Idle (0s cooldown)
            Time.timeScale = 8f;
            float surgeTrapWait = 0f;
            while (trap.State == ArenaTrapState.Active && surgeTrapWait < 3.5f)
            {
                for (int i = match.ActiveAgents.Count - 1; i >= 0; i--)
                {
                    if (match.ActiveAgents[i] != null)
                        UnityEngine.Object.DestroyImmediate(match.ActiveAgents[i].gameObject);
                }
                yield return null;
                surgeTrapWait += Time.unscaledDeltaTime;
            }
            Time.timeScale = 1f;

            Assert.That(mgr.IsPowerSurgeActive, Is.True, "PowerSurge must remain active when 18s ElectricFenceTrap expires.");
            Assert.That(trap.State, Is.EqualTo(ArenaTrapState.Idle),
                "Regression S2-1: ElectricFenceTrap finishing Active while PowerSurge is active must transition straight to Idle.");
            Assert.That(trap.StateRemainingSeconds, Is.EqualTo(0f).Within(0.001f),
                "Regression S2-1: ElectricFenceTrap finishing Active while PowerSurge is active must have 0s cooldown.");

            // 6. Double-touch idempotency + 30s lifetime + final 6s blink
            int activationsBefore = mgr.TotalOrbsActivatedCount;
            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(5f, 0f, 5f), PowerUpType.MaxAmmo, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup guardOrb = FindActiveOrb(mgr, PowerUpType.MaxAmmo);
            Assert.That(guardOrb, Is.Not.Null);
            Assert.That(guardOrb.TryInteract(match, player), Is.True);
            Assert.That(guardOrb.TryInteract(match, player), Is.False);
            Assert.That(mgr.TotalOrbsActivatedCount, Is.EqualTo(activationsBefore + 1));

            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(10f, 0f, 10f), PowerUpType.Carpenter, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup lifetimeOrb = FindActiveOrb(mgr, PowerUpType.Carpenter);
            Assert.That(lifetimeOrb, Is.Not.Null);
            Assert.That(lifetimeOrb.RemainingSeconds, Is.EqualTo(BalanceCatalog.PowerUpOrbLifetimeSeconds).Within(0.5f));

            Time.timeScale = 15f;
            bool sawBlinkOff = false;
            bool sawBlinkOn = false;
            float elapsedReal = 0f;
            while (lifetimeOrb.IsActiveInPool && elapsedReal < 3.5f)
            {
                for (int i = match.ActiveAgents.Count - 1; i >= 0; i--)
                {
                    if (match.ActiveAgents[i] != null)
                        UnityEngine.Object.DestroyImmediate(match.ActiveAgents[i].gameObject);
                }
                yield return null;
                elapsedReal += Time.unscaledDeltaTime;
                if (lifetimeOrb.IsActiveInPool && lifetimeOrb.RemainingSeconds <= BalanceCatalog.PowerUpOrbBlinkFinalSeconds)
                {
                    Renderer[] rends = lifetimeOrb.GetComponentsInChildren<Renderer>(true);
                    if (rends.Length > 0)
                    {
                        if (!rends[0].enabled) sawBlinkOff = true;
                        else sawBlinkOn = true;
                    }
                }
            }
            Time.timeScale = 1f;

            Assert.That(sawBlinkOff && sawBlinkOn, Is.True, "Power-up orb must blink during final 6s before despawn.");
            Assert.That(lifetimeOrb.IsActiveInPool, Is.False, "Power-up orb must expire and recycle after 30s lifetime.");
        }

        [UnityTest]
        public IEnumerator WP02_MysterySupplyBox_CycleClaimTimeout_RelocationWith950SpRefund_AndDisconnectUnlock()
        {
            CoopZombieMatchController match = CreateMatchWithPlayer("WP02", out CoopPlayerController player, out _);

            var anchorsRoot = Track(new GameObject("WP02_Anchors"));
            var anchors = new CoopSupplyBoxAnchor[4];
            string[] zoneIds = { "courtyard", "courtyard", "north_yard", "east_armory" };
            Vector3[] positions =
            {
                new Vector3(6f, 0.55f, 0f),
                new Vector3(-6f, 0.55f, 0f),
                new Vector3(6f, 0.55f, 12f),
                new Vector3(16f, 0.55f, 0f)
            };

            for (int i = 0; i < 4; i++)
            {
                var aGo = new GameObject($"Anchor_{i}");
                aGo.transform.SetParent(anchorsRoot.transform, false);
                aGo.transform.position = positions[i];
                var a = aGo.AddComponent<CoopSupplyBoxAnchor>();
                a.Configure(zoneIds[i]);
                anchors[i] = a;
            }

            var boxGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            boxGo.name = "WP02_MysteryBox";
            boxGo.transform.position = positions[0];
            var box = boxGo.AddComponent<CoopSupplyBox>();
            box.ConfigureAnchors(anchors, initialAnchorIndex: 0);

            yield return null;

            GrantFunds(match, sp: 25000);
            CoopSupplyBoxService sb = match.SupplyBox;
            Assert.That(sb.ActiveAnchorIndex, Is.EqualTo(0));
            Assert.That(sb.RelocateThreshold, Is.InRange(BalanceCatalog.SupplyBoxRelocateMinUses, BalanceCatalog.SupplyBoxRelocateMaxUses));

            // 1. 3.5s cycle -> 8.0s claim window -> claim equips weapon
            int spBeforeRoll = match.GetLocalLedger().SignalPoints;
            Assert.That(box.TryInteract(match, player), Is.True);
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBeforeRoll - BalanceCatalog.SupplyBoxCostSp));
            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Rolling));
            Assert.That(sb.StateRemainingSeconds, Is.EqualTo(BalanceCatalog.SupplyBoxCycleDurationSeconds).Within(0.05f));
            Assert.That(sb.HasLockedRoller, Is.True);

            sb.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.05f, out SupplyBoxTickEvent claimReadyEvt);
            Assert.That(claimReadyEvt, Is.EqualTo(SupplyBoxTickEvent.BecameClaimable));
            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Claimable));
            Assert.That(sb.StateRemainingSeconds, Is.EqualTo(BalanceCatalog.SupplyBoxClaimWindowSeconds).Within(0.05f));

            WeaponSpec rolledWeapon = sb.PendingWeapon;
            Assert.That(rolledWeapon, Is.Not.Null);
            Assert.That(box.TryInteract(match, player), Is.True);
            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Idle));
            Assert.That(player.Loadout.OwnsWeapon(rolledWeapon.Id), Is.True);

            // 2. Unclaimed weapon sinks back after 8.0s claim window
            Assert.That(box.TryInteract(match, player), Is.True);
            sb.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.05f, out _);
            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Claimable));
            WeaponSpec unclaimedWeapon = sb.PendingWeapon;
            Assert.That(unclaimedWeapon, Is.Not.Null);

            sb.Tick(BalanceCatalog.SupplyBoxClaimWindowSeconds + 0.05f, out SupplyBoxTickEvent expireEvt);
            Assert.That(expireEvt, Is.EqualTo(SupplyBoxTickEvent.ClaimExpired));
            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Idle));
            Assert.That(sb.HasLockedRoller, Is.False);
            Assert.That(player.Loadout.OwnsWeapon(unclaimedWeapon.Id), Is.False, "Unclaimed box weapon must sink back without equipping.");

            // 3. Unlock north_yard (keeping east_armory locked), roll until relocation triggers with 950 SP refund
            Assert.That(match.TryUnlockZoneDoor(new ZoneId("north_yard"), "North Signal Yard", 1000), Is.True);

            int safety = 0;
            while (sb.UsesAtCurrentAnchor < sb.RelocateThreshold && safety++ < 10)
            {
                Assert.That(box.TryInteract(match, player), Is.True);
                Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Rolling));
                sb.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.05f, out _);
                sb.Tick(BalanceCatalog.SupplyBoxClaimWindowSeconds + 0.05f, out _);
            }
            Assert.That(sb.UsesAtCurrentAnchor, Is.EqualTo(sb.RelocateThreshold));

            int spBeforeRelocTrigger = match.GetLocalLedger().SignalPoints;
            Assert.That(box.TryInteract(match, player), Is.True);
            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Relocating));
            Assert.That(sb.StateRemainingSeconds, Is.EqualTo(BalanceCatalog.SupplyBoxRelocateTransitSeconds).Within(0.05f));
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBeforeRelocTrigger),
                "Relocation roll must refund 950 SP immediately (net 0 SP cost).");

            Time.timeScale = 12f;
            float relocWait = 0f;
            while (sb.State == SupplyBoxState.Relocating && relocWait < 1.5f)
            {
                yield return null;
                relocWait += Time.unscaledDeltaTime;
            }
            Time.timeScale = 1f;

            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Idle));
            Assert.That(sb.ActiveAnchorIndex, Is.Not.EqualTo(0), "Box must shift to a different unlocked anchor.");
            Assert.That(sb.ActiveAnchorIndex, Is.Not.EqualTo(3), "Locked east_armory anchor 3 must not be selected.");

            // 4. Roller disconnect releases lock cleanly
            Assert.That(box.TryInteract(match, player), Is.True);
            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Rolling));
            Assert.That(sb.HasLockedRoller, Is.True);

            box.NotifyPlayerDisconnected(match.LocalPlayerId);
            Assert.That(sb.HasLockedRoller, Is.False);
            Assert.That(sb.State, Is.EqualTo(SupplyBoxState.Idle));
            Assert.That(box.TryInteract(match, player), Is.True, "Box must be rollable again after roller disconnect.");
        }

        [UnityTest]
        public IEnumerator WP03_OutOfBoundsZombieKillOutsideWindow_SuppressesPowerUp_AndInteriorKillClampsToNavMesh()
        {
            CreateNavMeshFloor("WP03_Interior", new Vector3(0f, -0.5f, 0f), new Vector3(24f, 1f, 24f));
            CoopZombieMatchController match = CreateMatchWithPlayer("WP03", out CoopPlayerController player, out _);

            var barGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            barGo.name = "WP03_Barricade";
            barGo.transform.position = new Vector3(0f, 1.2f, 11.5f);
            var ext = new GameObject("ExteriorPoint").transform;
            ext.SetParent(barGo.transform, false);
            ext.position = new Vector3(0f, 0f, 13.5f);
            var intr = new GameObject("InteriorPoint").transform;
            intr.SetParent(barGo.transform, false);
            intr.position = new Vector3(0f, 0f, 9.5f);
            var bar = barGo.AddComponent<CoopBarricadeWindow>();
            bar.Configure("wp03_win", "courtyard", ext, intr, Array.Empty<GameObject>());
            match.RegisterDynamicBarricade(bar);

            yield return null;

            CoopPowerUpManager mgr = match.PowerUpManager;

            // Exterior zombie (outside window, HasEnteredArena == false)
            CoopZombieAgent exteriorZombie = SpawnTestZombie(
                "WP03_ExteriorZombie",
                new Vector3(0f, 0f, 15.0f),
                301,
                ZombieArchetype.Shambler,
                50f,
                match,
                player.transform,
                bar);
            Assert.That(exteriorZombie.HasEnteredArena, Is.False);

            // Force 100% pity drop eligibility so only out-of-bounds gate decides
            for (int k = 0; k < 150; k++)
            {
                if (mgr.DropPool.GetCurrentDropChance() >= 1.0f)
                    break;
                mgr.DropPool.TryRollDrop(1, out _);
            }

            Assert.That(mgr.TryRollAndSpawnFromKill(exteriorZombie, 1, out _), Is.False,
                "Exterior kill outside barricade window must never spawn a Power-Up orb.");
            Assert.That(mgr.SuppressedOutOfBoundsDropCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(mgr.ActiveOrbCount, Is.EqualTo(0));

            // Position on exterior side of barricade even if hasEnteredArena=true -> still suppressed
            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(0f, 0f, 14.5f), PowerUpType.MaxAmmo, hasEnteredArena: true), Is.False);
            Assert.That(mgr.ActiveOrbCount, Is.EqualTo(0));

            // Far off-NavMesh position -> suppressed
            Assert.That(mgr.TrySpawnPowerUpAt(new Vector3(400f, 0f, 400f), PowerUpType.MaxAmmo, hasEnteredArena: true), Is.False);
            Assert.That(mgr.ActiveOrbCount, Is.EqualTo(0));

            // Interior zombie kill (HasEnteredArena == true) -> spawns clamped to reachable interior NavMesh
            CoopZombieAgent interiorZombie = SpawnTestZombie(
                "WP03_InteriorZombie",
                new Vector3(2.0f, 0.25f, 4.0f),
                302,
                ZombieArchetype.Shambler,
                50f,
                match,
                player.transform,
                barricade: null);
            Assert.That(interiorZombie.HasEnteredArena, Is.True);

            mgr.OnNewWave();
            PowerUpType dropped = default;
            bool spawnedInterior = false;
            for (int attempt = 0; attempt < 150; attempt++)
            {
                if (mgr.DropPool.DropsThisWave >= CoopPowerUpDropPool.GetMaxDropsForWave(1))
                    mgr.OnNewWave();
                if (mgr.TryRollAndSpawnFromKill(interiorZombie, 1, out dropped))
                {
                    spawnedInterior = true;
                    break;
                }
            }
            Assert.That(spawnedInterior, Is.True,
                "Valid interior kill must spawn Power-Up orb on reachable NavMesh.");
            Assert.That(mgr.ActiveOrbCount, Is.EqualTo(1));

            CoopPowerUpPickup orb = FindActiveOrb(mgr, dropped);
            Assert.That(orb, Is.Not.Null);
            Assert.That(NavMesh.SamplePosition(player.transform.position, out NavMeshHit playerHit, 3.0f, NavMesh.AllAreas), Is.True);
            Assert.That(NavMesh.SamplePosition(orb.transform.position, out NavMeshHit hit, 1.5f, NavMesh.AllAreas), Is.True);
            var path = new NavMeshPath();
            Assert.That(NavMesh.CalculatePath(playerHit.position, hit.position, NavMesh.AllAreas, path), Is.True);
            Assert.That(path.status, Is.EqualTo(NavMeshPathStatus.PathComplete));
        }

        [UnityTest]
        public IEnumerator WP04_PowerUpInteractionPriority_AndZeroAllocSteadyStateGc()
        {
            CreateNavMeshFloor("WP04", new Vector3(0f, -0.5f, 0f), new Vector3(40f, 1f, 40f));
            CoopZombieMatchController match = CreateMatchWithPlayer("WP04", out CoopPlayerController player, out Camera cam, addHud: true);

            // Supply Box setup for steady-state Update + visuals
            var anchorGo = Track(new GameObject("WP04_BoxAnchor"));
            anchorGo.transform.position = new Vector3(8f, 0.55f, 8f);
            var anchor = anchorGo.AddComponent<CoopSupplyBoxAnchor>();
            anchor.Configure("courtyard");

            var boxGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            boxGo.name = "WP04_Box";
            boxGo.transform.position = new Vector3(8f, 0.55f, 8f);
            var box = boxGo.AddComponent<CoopSupplyBox>();
            box.ConfigureAnchors(new[] { anchor }, 0);

            yield return null;

            GrantFunds(match, sp: 10000);

            // Part A: Revive (100) > PowerUp (90) > Barricade (60) > Station (50)
            var wallGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            wallGo.name = "WP04_WallBuy";
            wallGo.transform.position = new Vector3(-0.35f, 1.4f, 1.8f);
            wallGo.GetComponent<Collider>().isTrigger = true;
            var wallBuy = wallGo.AddComponent<CoopWallBuy>();
            wallBuy.Configure("wpn_m870_pump");

            var barGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            barGo.name = "WP04_Barricade";
            barGo.transform.position = new Vector3(0.35f, 1.4f, 1.8f);
            barGo.GetComponent<Collider>().isTrigger = true;
            var bar = barGo.AddComponent<CoopBarricadeWindow>();
            bar.Configure("wp04_win", "courtyard", null, null, Array.Empty<GameObject>());
            match.RegisterDynamicBarricade(bar);
            match.DamageBarricade(bar.SocketId);

            Assert.That(match.PowerUpManager.TrySpawnPowerUpAt(new Vector3(0f, 0f, 0.85f), PowerUpType.DoubleSignal, hasEnteredArena: true), Is.True);
            CoopPowerUpPickup orb = FindActiveOrb(match.PowerUpManager, PowerUpType.DoubleSignal);
            Assert.That(orb, Is.Not.Null);

            var downedGo = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            downedGo.name = "WP04_DownedTeammate";
            downedGo.transform.position = new Vector3(0f, 1.4f, 1.65f);
            downedGo.GetComponent<Collider>().isTrigger = true;
            var downed = downedGo.AddComponent<CoopDownedTeammateInteractable>();
            downed.Configure(2, "Voss", isDowned: true);

            Physics.SyncTransforms();

            CoopInteractionSensor sensor = player.InteractionSensor;
            sensor.TickProbe(cam.transform, 0.016f, allowInputExecution: false);
            Assert.That(sensor.CurrentPriority, Is.EqualTo(InteractPriority.ReviveTeammate));

            downed.SetDownedState(false);
            sensor.TickProbe(cam.transform, 0.016f, allowInputExecution: false);
            Assert.That(sensor.CurrentPriority, Is.EqualTo(InteractPriority.PowerUpOrb),
                "Power-Up orb (90) must outrank Barricade (60) and Station (50).");

            orb.ForceRecycle();
            sensor.TickProbe(cam.transform, 0.016f, allowInputExecution: false);
            Assert.That(sensor.ActiveBarricadeTarget, Is.EqualTo(bar));
            Assert.That(sensor.ActiveStationTarget, Is.EqualTo(wallBuy));

            // Part B: 60 steady-state frames with active orbs, buffs, Supply Box rolling, and HUD allocate 0 B GC
            match.PowerUpManager.ActivatePowerUp(PowerUpType.DoubleSignal);
            match.PowerUpManager.ActivatePowerUp(PowerUpType.InstaDismember);
            match.PowerUpManager.ActivatePowerUp(PowerUpType.PowerSurge);
            Assert.That(match.PowerUpManager.TrySpawnPowerUpAt(new Vector3(6f, 0f, 6f), PowerUpType.MaxAmmo, true), Is.True);
            Assert.That(match.PowerUpManager.TrySpawnPowerUpAt(new Vector3(-6f, 0f, 6f), PowerUpType.Carpenter, true), Is.True);
            Assert.That(match.PowerUpManager.TrySpawnPowerUpAt(new Vector3(0f, 0f, -6f), PowerUpType.PowerSurge, true), Is.True);
            Assert.That(box.TryInteract(match, player), Is.True);

            for (int w = 0; w < 12; w++)
            {
                sensor.TickProbe(cam.transform, 1f / 60f, allowInputExecution: false);
                yield return null;
            }

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                sensor.TickProbe(cam.transform, 1f / 60f, allowInputExecution: false);
                yield return null;
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                $"60 steady-state frames of active Power-Up orbs, buffs, Supply Box, InteractionSensor, and HUD allocated {gcAfter - gcBefore} B.");
        }

        private static void TeleportPlayerSafe(CoopPlayerController player, Vector3 worldPos)
        {
            var cc = player.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            player.transform.position = worldPos;
            if (cc != null) cc.enabled = true;
            Physics.SyncTransforms();
        }

        private static Vector3 AimPlayerAt(CoopPlayerController player, Vector3 targetWorldPos)
        {
            Vector3 eyeOrigin = player.EyeTransform.position;
            Vector3 dir = targetWorldPos - eyeOrigin;
            if (dir.sqrMagnitude < 0.0001f)
                dir = player.transform.forward;
            dir.Normalize();

            Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
            if (flatDir.sqrMagnitude > 0.0001f)
                player.transform.rotation = Quaternion.LookRotation(flatDir.normalized, Vector3.up);

            player.EyeTransform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            return dir;
        }

        private static Vector3 FindZombieHitboxPoint(CoopZombieAgent zAgent, HitZoneKind preferredZone, Vector3 fallbackWorldPos)
        {
            if (zAgent == null)
                return fallbackWorldPos;

            CoopZombieHitbox[] hitboxes = zAgent.GetComponentsInChildren<CoopZombieHitbox>(includeInactive: false);
            for (int i = 0; i < hitboxes.Length; i++)
            {
                CoopZombieHitbox hb = hitboxes[i];
                if (hb == null || hb.Zone != preferredZone)
                    continue;
                Collider col = hb.GetComponent<Collider>();
                if (col != null && col.enabled)
                    return col.bounds.center;
            }
            return fallbackWorldPos;
        }

        private static Vector3 FindClearNavMeshAimPosition(
            CoopZombieMatchController match,
            CoopZombieAgent target,
            float distanceMeters)
        {
            Vector3 targetCenter = target.BodyWorldCenter;
            int linecastMask = CoopBallisticsResolver.DefaultSafeHitMask;
            float[] anglesDeg = { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f };
            Vector3 baseDir = (new Vector3(0f, 0f, -4f) - target.transform.position);
            baseDir.y = 0f;
            if (baseDir.sqrMagnitude < 0.01f)
                baseDir = Vector3.back;
            baseDir.Normalize();

            for (int i = 0; i < anglesDeg.Length; i++)
            {
                Vector3 candidateDir = Quaternion.Euler(0f, anglesDeg[i], 0f) * baseDir;
                Vector3 candidatePos = target.transform.position + candidateDir * distanceMeters;
                if (!NavMesh.SamplePosition(candidatePos, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
                    continue;
                if (!match.IsPositionOnInteriorSideOfBarricades(hit.position))
                    continue;

                Vector3 candidateEye = hit.position + Vector3.up * 1.65f;
                if (Physics.Linecast(candidateEye, targetCenter, out RaycastHit hitInfo, linecastMask, QueryTriggerInteraction.Ignore))
                {
                    if (hitInfo.collider.GetComponentInParent<CoopZombieAgent>() != target)
                        continue;
                }

                return hit.position + Vector3.up * 1.05f;
            }

            return new Vector3(0f, 1.05f, -4f);
        }

        [UnityTest]
        public IEnumerator WP05_Full1PSolo_Wave1To15_Playthrough_On_CZ_Arena_AshCreek()
        {
#if !UNITY_EDITOR
            Assert.Ignore("Arena scene PlayMode loading uses EditorSceneManager in UNITY_EDITOR.");
            yield break;
#else
            var consoleErrors = new List<string>();
            void OnLog(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception)
                    consoleErrors.Add($"{type}: {condition}");
            }

            Application.logMessageReceived += OnLog;
            try
            {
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
                WeaponRuntimeAdapter weaponAdapter = player != null ? player.GetComponent<WeaponRuntimeAdapter>() : null;
                CoopPowerUpManager powerUpMgr = UnityEngine.Object.FindAnyObjectByType<CoopPowerUpManager>();
                CoopSupplyBox supplyBox = UnityEngine.Object.FindAnyObjectByType<CoopSupplyBox>();
                CoopArenaTrapInteractable electricTrap = UnityEngine.Object.FindAnyObjectByType<CoopArenaTrapInteractable>();
                CoopPowerGenerator generator = UnityEngine.Object.FindAnyObjectByType<CoopPowerGenerator>();
                CoopOverclockBench overclockBench = UnityEngine.Object.FindAnyObjectByType<CoopOverclockBench>();
                CoopExfilRadio exfilRadio = UnityEngine.Object.FindAnyObjectByType<CoopExfilRadio>();
                CoopPerkMachine[] perks = UnityEngine.Object.FindObjectsByType<CoopPerkMachine>();
                CoopZoneDoor[] doors = UnityEngine.Object.FindObjectsByType<CoopZoneDoor>();
                CoopBarricadeWindow[] windows = UnityEngine.Object.FindObjectsByType<CoopBarricadeWindow>();
                CoopZombieSpawnPoint[] spawnPoints = UnityEngine.Object.FindObjectsByType<CoopZombieSpawnPoint>();

                Assert.That(match, Is.Not.Null);
                Assert.That(player, Is.Not.Null);
                Assert.That(weaponAdapter, Is.Not.Null, "CZ_Arena_AshCreek player must have WeaponRuntimeAdapter.");
                Assert.That(powerUpMgr, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopPowerUpManager.");
                Assert.That(supplyBox, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopSupplyBox.");
                Assert.That(supplyBox.Anchors.Length, Is.EqualTo(4), "CZ_Arena_AshCreek CoopSupplyBox must have 4 anchors.");
                Assert.That(electricTrap, Is.Not.Null, "CZ_Arena_AshCreek must contain CoopArenaTrapInteractable.");
                Assert.That(generator, Is.Not.Null);
                Assert.That(overclockBench, Is.Not.Null);
                Assert.That(exfilRadio, Is.Not.Null);
                Assert.That(perks.Length, Is.EqualTo(6));
                Assert.That(doors.Length, Is.EqualTo(2));
                Assert.That(windows.Length, Is.EqualTo(8));
                Assert.That(spawnPoints.Length, Is.EqualTo(8));
                Assert.That(match.ThemeCatalog.PowerUpMaxAmmoPrefab, Is.Not.Null);
                Assert.That(match.ThemeCatalog.PowerUpDoubleSignalPrefab, Is.Not.Null);
                Assert.That(match.ThemeCatalog.PowerUpInstaDismemberPrefab, Is.Not.Null);
                Assert.That(match.ThemeCatalog.PowerUpCarpenterPrefab, Is.Not.Null);
                Assert.That(match.ThemeCatalog.PowerUpPowerSurgePrefab, Is.Not.Null);

                var seenArchetypes = new HashSet<ZombieArchetype>();
                var activatedPowerUps = new HashSet<PowerUpType>();
                var w10BossIds = new HashSet<int>();
                var w15BossIds = new HashSet<int>();
                int blackoutWavesObserved = 0;
                bool verifiedCrawlerAndHeadPop = false;
                bool verifiedElectricTrapKill = false;
                uint shotSeq = 1;
                var navCheckPath = new NavMeshPath();

                void VerifyAllActiveOrbsOnInteriorNavMesh(bool collectOrbs)
                {
                    Assert.That(NavMesh.SamplePosition(player.transform.position, out NavMeshHit playerHit, 3.0f, NavMesh.AllAreas), Is.True);
                    CoopPowerUpPickup[] activeOrbs = powerUpMgr.GetComponentsInChildren<CoopPowerUpPickup>(includeInactive: false);
                    for (int i = 0; i < activeOrbs.Length; i++)
                    {
                        CoopPowerUpPickup orb = activeOrbs[i];
                        if (orb == null || !orb.IsActiveInPool)
                            continue;

                        Assert.That(match.IsPositionOnInteriorSideOfBarricades(orb.transform.position), Is.True,
                            $"Active orb {orb.PowerUpType} at {orb.transform.position} must not be outside barricade windows.");
                        Assert.That(NavMesh.SamplePosition(orb.transform.position, out NavMeshHit hit, 1.5f, NavMesh.AllAreas), Is.True);
                        Assert.That(NavMesh.CalculatePath(playerHit.position, hit.position, NavMesh.AllAreas, navCheckPath), Is.True);
                        Assert.That(navCheckPath.status, Is.EqualTo(NavMeshPathStatus.PathComplete));

                        if (collectOrbs)
                        {
                            PowerUpType pType = orb.PowerUpType;
                            if (orb.TryInteract(match, player))
                                activatedPowerUps.Add(pType);
                        }
                    }
                }

                // =========================================================================
                // PHASE A: Real Wave 1 Exterior Spawn + Barricade Tear/Vault + NavMesh Path
                // =========================================================================
                Time.timeScale = 10f;
                float intermissionWait = 0f;
                while (match.Phase == MatchPhase.Intermission && intermissionWait < 1.5f)
                {
                    yield return null;
                    intermissionWait += Time.unscaledDeltaTime;
                }
                Assert.That(match.CurrentWave, Is.EqualTo(1));
                Assert.That(match.Phase, Is.Not.EqualTo(MatchPhase.Intermission), "Wave 1 must start naturally via MatchController.Update.");

                bool sawBarricadeTear = false;
                bool sawPlankDecremented = false;
                CoopZombieAgent combatZombie = null;
                float breachElapsed = 0f;
                while (breachElapsed < 7.5f)
                {
                    player.RegenerateHealth(100f);

                    for (int w = 0; w < windows.Length; w++)
                    {
                        if (match.GetBarricadePlanks(windows[w].SocketId) < BalanceCatalog.MaxBarricadePlanks)
                        {
                            sawPlankDecremented = true;
                            break;
                        }
                    }

                    for (int i = 0; i < match.ActiveAgents.Count; i++)
                    {
                        CoopZombieAgent z = match.ActiveAgents[i];
                        if (z == null || z.IsDead)
                            continue;
                        if (z.BarricadeTearCycleCount >= 1)
                            sawBarricadeTear = true;

                        if (z.BarricadeTearCycleCount >= 1 && z.HasEnteredArena)
                        {
                            NavMeshAgent nav = z.GetComponent<NavMeshAgent>();
                            if (nav != null && nav.enabled && nav.isOnNavMesh &&
                                match.IsPositionOnInteriorSideOfBarricades(z.transform.position) &&
                                (nav.hasPath || nav.velocity.sqrMagnitude > 0.005f))
                            {
                                combatZombie = z;
                                break;
                            }
                        }
                    }

                    if (sawBarricadeTear && sawPlankDecremented && combatZombie != null)
                        break;

                    yield return null;
                    breachElapsed += Time.unscaledDeltaTime;
                }
                Time.timeScale = 1f;

                Assert.That(sawBarricadeTear, Is.True, "Wave 1 Shambler spawned from exterior must tear barricade plank(s) (BarricadeTearCycleCount >= 1).");
                Assert.That(sawPlankDecremented, Is.True, "Courtyard barricade window plank count must decrement during live tear.");
                Assert.That(combatZombie, Is.Not.Null, "Wave 1 Shambler must finish vaulting (HasEnteredArena) and path on NavMeshAgent into courtyard.");
                Assert.That(combatZombie.HasEnteredArena, Is.True);

                // =========================================================================
                // PHASE B: Real Firearm Ballistics (TryFire) + Crawler + Head-Pop + Reload + Quick-Melee
                // =========================================================================
                Vector3 aimSpot = FindClearNavMeshAimPosition(match, combatZombie, distanceMeters: 4.2f);
                TeleportPlayerSafe(player, aimSpot);
                weaponAdapter.SetAiming(true);

                int spBeforeCombat = match.GetLocalLedger().SignalPoints;
                int magBeforeCombat = player.Loadout.ActiveSlot.AmmoInMag;

                Vector3 legPt1 = FindZombieHitboxPoint(combatZombie, HitZoneKind.LeftLeg, combatZombie.transform.position + Vector3.up * 0.29f);
                Vector3 aimDir1 = AimPlayerAt(player, legPt1);
                Assert.That(weaponAdapter.TryFire(++shotSeq, player.EyeTransform.position, aimDir1, out CoopWeaponShotResult legShot1), Is.True);
                Assert.That(legShot1.HitTier, Is.Not.EqualTo(CoopHitFeedbackTier.None), "First real M9 shot must hit zombie hitbox.");
                Assert.That(legShot1.HitZone == HitZoneKind.LeftLeg || legShot1.HitZone == HitZoneKind.RightLeg, Is.True,
                    $"Expected leg hitzone, got {legShot1.HitZone}.");

                yield return new WaitForSeconds(0.22f);
                Physics.SyncTransforms();

                Vector3 legPt2 = FindZombieHitboxPoint(combatZombie, HitZoneKind.LeftLeg, combatZombie.transform.position + Vector3.up * 0.29f);
                Vector3 aimDir2 = AimPlayerAt(player, legPt2);
                Assert.That(weaponAdapter.TryFire(++shotSeq, player.EyeTransform.position, aimDir2, out CoopWeaponShotResult legShot2), Is.True);
                Assert.That(legShot2.HitTier, Is.EqualTo(CoopHitFeedbackTier.KillOrDismember));
                Assert.That(combatZombie.IsCrawler, Is.True, "2 real M9 leg shots on Wave 1 Shambler must sever leg and convert to Crawler.");
                Assert.That(combatZombie.IsDead, Is.False);

                yield return new WaitForSeconds(0.22f);
                Physics.SyncTransforms();

                Vector3 headPt = FindZombieHitboxPoint(combatZombie, HitZoneKind.Head, combatZombie.HeadWorldCenter);
                Vector3 aimDir3 = AimPlayerAt(player, headPt);
                Assert.That(weaponAdapter.TryFire(++shotSeq, player.EyeTransform.position, aimDir3, out CoopWeaponShotResult headKillShot), Is.True);
                Assert.That(headKillShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.KillOrDismember));
                Assert.That(headKillShot.HitZone, Is.EqualTo(HitZoneKind.Head));
                Assert.That(combatZombie.IsDead, Is.True, "Headshot via WeaponRuntimeAdapter.TryFire must kill Crawler.");
                Assert.That(combatZombie.WasHeadPopped, Is.True, "Lethal headshot via WeaponRuntimeAdapter.TryFire must trigger Head-Pop.");
                seenArchetypes.Add(ZombieArchetype.Shambler);
                verifiedCrawlerAndHeadPop = true;

                Assert.That(match.GetLocalLedger().SignalPoints, Is.GreaterThan(spBeforeCombat), "Real ballistic hits/kill must award SP.");
                Assert.That(player.Loadout.ActiveSlot.AmmoInMag, Is.EqualTo(magBeforeCombat - 3), "3 real TryFire shots must deplete magazine by 3.");

                // Mechanical Reload driven by WeaponRuntimeAdapter.Update()
                weaponAdapter.SetAiming(false);
                weaponAdapter.BeginOrResumeReload(hasQuickHands: false);
                Assert.That(weaponAdapter.IsReloading, Is.True);
                Time.timeScale = 5f;
                float reloadWait = 0f;
                while (weaponAdapter.IsReloading && reloadWait < 1.5f)
                {
                    player.RegenerateHealth(100f);
                    yield return null;
                    reloadWait += Time.unscaledDeltaTime;
                }
                Time.timeScale = 1f;
                Assert.That(weaponAdapter.IsReloading, Is.False, "Mechanical reload must complete naturally via Update().");
                Assert.That(player.Loadout.ActiveSlot.AmmoInMag, Is.EqualTo(player.Loadout.ActiveSlot.EffectiveMagazineSize));

                // Quick-Melee against a second live interior Wave 1 zombie
                CoopZombieAgent meleeZombie = null;
                Time.timeScale = 10f;
                float meleeSearchWait = 0f;
                while (meleeZombie == null && meleeSearchWait < 4.5f)
                {
                    player.RegenerateHealth(100f);
                    for (int i = 0; i < match.ActiveAgents.Count; i++)
                    {
                        CoopZombieAgent cand = match.ActiveAgents[i];
                        if (cand != null && !cand.IsDead && cand.HasEnteredArena &&
                            match.IsPositionOnInteriorSideOfBarricades(cand.transform.position))
                        {
                            meleeZombie = cand;
                            break;
                        }
                    }
                    if (meleeZombie == null)
                    {
                        yield return null;
                        meleeSearchWait += Time.unscaledDeltaTime;
                    }
                }
                Time.timeScale = 1f;
                Assert.That(meleeZombie, Is.Not.Null, "A second Wave 1 Shambler must enter courtyard for Quick-Melee verification.");

                Vector3 meleeSpot = FindClearNavMeshAimPosition(match, meleeZombie, distanceMeters: 1.20f);
                TeleportPlayerSafe(player, meleeSpot);
                AimPlayerAt(player, meleeZombie.BodyWorldCenter);
                player.Stamina.Restore(100f);
                int spBeforeMelee = match.GetLocalLedger().SignalPoints;
                float hpBeforeMelee = meleeZombie.CurrentHealth;
                Assert.That(player.RequestQuickMelee(), Is.True);

                float meleeWait = 0f;
                while (!player.LastMeleeResult.Hit && meleeWait < 0.35f)
                {
                    if (!meleeZombie.IsDead)
                        AimPlayerAt(player, meleeZombie.BodyWorldCenter);
                    yield return null;
                    meleeWait += Time.unscaledDeltaTime;
                }
                Assert.That(player.LastMeleeResult.Hit, Is.True, "Real Quick-Melee swing must connect with interior Wave 1 zombie.");
                Assert.That(meleeZombie.CurrentHealth < hpBeforeMelee || meleeZombie.IsDead, Is.True);
                Assert.That(match.GetLocalLedger().SignalPoints, Is.GreaterThan(spBeforeMelee), "Quick-Melee hit must award SP.");

                // Clear remaining Wave 1 zombies cleanly before Phase C station tour
                void ProcessZombieForPlaythrough(CoopZombieAgent zAgent, int wave)
                {
                    if (zAgent == null || zAgent.IsDead)
                        return;

                    seenArchetypes.Add(zAgent.Archetype);
                    if (wave == 10 && zAgent.Archetype == ZombieArchetype.SignalHusk)
                        w10BossIds.Add(zAgent.EntityId);
                    else if (wave == 15 && zAgent.Archetype == ZombieArchetype.SignalHusk)
                        w15BossIds.Add(zAgent.EntityId);

                    int lethal = Mathf.CeilToInt(zAgent.CurrentHealth + 250f);
                    zAgent.ApplyDamage(lethal, HitZoneKind.Head, isHeadshot: true, AmmoModType.ArcChain, player);
                    UnityEngine.Object.Destroy(zAgent.gameObject);
                    VerifyAllActiveOrbsOnInteriorNavMesh(collectOrbs: true);
                }

                // =========================================================================
                // PHASE C: Doors, Power Grid, 6 Perks Check + 4-Slot Purchase, Overclock,
                //          Real Update() Supply Box, Real NavMeshAgent ElectricFenceTrap + PowerSurge Expiry
                // =========================================================================
                GrantFunds(match, sp: 60000, salvage: 1500);

                // Unlock both Zone Doors (north_yard, east_armory) & turn on Power Grid
                var unlockedZoneSet = new HashSet<string>();
                for (int i = 0; i < doors.Length; i++)
                {
                    Assert.That(doors[i].TryInteract(match, player), Is.True, $"Door {doors[i].name} must unlock.");
                    Assert.That(doors[i].IsUnlocked, Is.True);
                    unlockedZoneSet.Add(doors[i].ZoneId.Value);
                }
                Assert.That(unlockedZoneSet.Contains("north_yard"), Is.True);
                Assert.That(unlockedZoneSet.Contains("east_armory"), Is.True);

                Assert.That(generator.TryInteract(match, player), Is.True, "Power Grid must activate (1500 SP).");
                Assert.That(match.PowerGridOnline, Is.True);

                // Verify all 6 Perk types exist, purchase 4 perks via scene machines, and confirm 4-slot cap
                var scenePerkTypes = new HashSet<PerkType>();
                PerkType[] fourToBuy = { PerkType.VanguardRig, PerkType.QuickHands, PerkType.FieldMedic, PerkType.Overdrive };
                CoopPerkMachine fifthPerkMachine = null;
                for (int i = 0; i < perks.Length; i++)
                    scenePerkTypes.Add(perks[i].PerkType);

                Assert.That(scenePerkTypes.Contains(PerkType.VanguardRig), Is.True);
                Assert.That(scenePerkTypes.Contains(PerkType.QuickHands), Is.True);
                Assert.That(scenePerkTypes.Contains(PerkType.FieldMedic), Is.True);
                Assert.That(scenePerkTypes.Contains(PerkType.Overdrive), Is.True);
                Assert.That(scenePerkTypes.Contains(PerkType.HollowPoint), Is.True);
                Assert.That(scenePerkTypes.Contains(PerkType.DeadEye), Is.True);

                for (int p = 0; p < fourToBuy.Length; p++)
                {
                    for (int i = 0; i < perks.Length; i++)
                    {
                        if (perks[i].PerkType == fourToBuy[p])
                        {
                            Assert.That(perks[i].TryInteract(match, player), Is.True, $"Perk {fourToBuy[p]} must purchase cleanly.");
                            break;
                        }
                    }
                }
                for (int i = 0; i < perks.Length; i++)
                {
                    if (perks[i].PerkType == PerkType.HollowPoint)
                    {
                        fifthPerkMachine = perks[i];
                        break;
                    }
                }
                Assert.That(fifthPerkMachine, Is.Not.Null);
                Assert.That(fifthPerkMachine.CanExecute(match, player), Is.False, "5th perk must be blocked by 4-slot cap.");

                // Overclock T1 -> T2 + AmmoMod
                Assert.That(match.TryOverclockWeapon(player), Is.True);
                Assert.That(player.Loadout.ActiveSlot.OverclockTier, Is.EqualTo(OverclockTier.Tier1));
                Assert.That(match.TryOverclockWeapon(player), Is.True);
                Assert.That(player.Loadout.ActiveSlot.OverclockTier, Is.EqualTo(OverclockTier.Tier2));
                Assert.That(match.TryPurchaseAmmoMod(player, AmmoModType.ArcChain), Is.True);
                Assert.That(player.Loadout.ActiveSlot.AmmoMod, Is.EqualTo(AmmoModType.ArcChain));

                // Mystery Supply Box driven naturally by CoopSupplyBox.Update() (3.5s cycle -> Claim -> Relocation 950 SP refund)
                Assert.That(supplyBox.TryInteract(match, player), Is.True);
                Assert.That(match.SupplyBox.State, Is.EqualTo(SupplyBoxState.Rolling));

                Time.timeScale = 10f;
                float boxCycleWait = 0f;
                while (match.SupplyBox.State == SupplyBoxState.Rolling && boxCycleWait < 1.5f)
                {
                    player.RegenerateHealth(100f);
                    yield return null;
                    boxCycleWait += Time.unscaledDeltaTime;
                }
                Time.timeScale = 1f;

                Assert.That(match.SupplyBox.State, Is.EqualTo(SupplyBoxState.Claimable), "CoopSupplyBox.Update() must advance 3.5s cycle into Claimable.");
                Assert.That(supplyBox.TryInteract(match, player), Is.True, "First Supply Box weapon claim must succeed.");

                int relocGuard = 0;
                Time.timeScale = 15f;
                while (match.SupplyBox.UsesAtCurrentAnchor < match.SupplyBox.RelocateThreshold && relocGuard++ < 10)
                {
                    Assert.That(supplyBox.TryInteract(match, player), Is.True);
                    float rollWait = 0f;
                    while (match.SupplyBox.State == SupplyBoxState.Rolling && rollWait < 1.2f)
                    {
                        player.RegenerateHealth(100f);
                        yield return null;
                        rollWait += Time.unscaledDeltaTime;
                    }
                    Assert.That(match.SupplyBox.State, Is.EqualTo(SupplyBoxState.Claimable));
                    Assert.That(supplyBox.TryInteract(match, player), Is.True);
                }
                Time.timeScale = 1f;

                int spBeforeBoxReloc = match.GetLocalLedger().SignalPoints;
                Assert.That(supplyBox.TryInteract(match, player), Is.True);
                Assert.That(match.SupplyBox.State, Is.EqualTo(SupplyBoxState.Relocating));
                Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBeforeBoxReloc), "Relocation must refund 950 SP.");
                Time.timeScale = 12f;
                float waitBox = 0f;
                while (match.SupplyBox.State == SupplyBoxState.Relocating && waitBox < 1.5f)
                {
                    player.RegenerateHealth(100f);
                    yield return null;
                    waitBox += Time.unscaledDeltaTime;
                }
                Time.timeScale = 1f;
                Assert.That(match.SupplyBox.ActiveAnchorIndex, Is.Not.EqualTo(0), "Supply Box must relocate to another unlocked anchor.");

                // Clear any active zombies before isolated NavMesh trap walk-in test
                for (int i = match.ActiveAgents.Count - 1; i >= 0; i--)
                    ProcessZombieForPlaythrough(match.ActiveAgents[i], match.CurrentWave);

                // ElectricFenceTrap: real zombie walking along NavMeshAgent into HazardCenter + PowerSurge expiry suppression
                TeleportPlayerSafe(player, new Vector3(0f, 1.05f, 18.5f));
                GameObject trapPrefab = match.ThemeCatalog.GetZombiePrefab(ZombieArchetype.Shambler);
                Vector3 trapSpawnPos = NavMesh.SamplePosition(new Vector3(0f, 0f, 12.2f), out NavMeshHit trapNavHit, 2.0f, NavMesh.AllAreas)
                    ? trapNavHit.position
                    : new Vector3(0f, 0f, 12.2f);
                GameObject trapZombieGo = trapPrefab != null
                    ? UnityEngine.Object.Instantiate(trapPrefab, trapSpawnPos, Quaternion.identity)
                    : new GameObject("TrapWalkInShambler");
                trapZombieGo.transform.position = trapSpawnPos;
                CoopZombieAgent trapShambler = trapZombieGo.GetComponent<CoopZombieAgent>() ?? trapZombieGo.AddComponent<CoopZombieAgent>();
                trapShambler.Initialize(88001, ZombieArchetype.Shambler, 120f, match.Catalog.Zombies[ZombieArchetype.Shambler], match, null, player.transform, match.ThemeCatalog);
                match.RegisterDynamicAgent(trapShambler);
                NavMeshAgent trapNav = trapShambler.GetComponent<NavMeshAgent>();
                Assert.That(trapNav, Is.Not.Null);
                Assert.That(trapNav.enabled && trapNav.isOnNavMesh, Is.True, "Trap test zombie must have active NavMeshAgent on North Yard NavMesh.");

                float hpPlayerBeforeTrap = player.CurrentHealth;
                Assert.That(electricTrap.TryInteract(match, player), Is.True);
                Assert.That(electricTrap.State, Is.EqualTo(ArenaTrapState.Active));

                Time.timeScale = 4f;
                float trapKillWait = 0f;
                while (trapShambler != null && !trapShambler.IsDead && trapKillWait < 3.5f)
                {
                    player.RegenerateHealth(100f);
                    yield return null;
                    trapKillWait += Time.unscaledDeltaTime;
                }
                Assert.That(trapShambler == null || trapShambler.IsDead, Is.True, "ElectricFenceTrap must kill real NavMeshAgent zombie walking into HazardCenter.");
                Assert.That(player.CurrentHealth, Is.EqualTo(hpPlayerBeforeTrap).Within(0.01f), "Trap must deal 0 damage to player.");
                verifiedElectricTrapKill = true;
                seenArchetypes.Add(ZombieArchetype.Shambler);
                if (trapShambler != null)
                    UnityEngine.Object.Destroy(trapShambler.gameObject);

                // Spawn & pick up PowerSurge while trap is Active -> verify active-trap-expiry goes straight to Idle (0s cooldown)
                Assert.That(electricTrap.State, Is.EqualTo(ArenaTrapState.Active));
                Assert.That(powerUpMgr.TrySpawnPowerUpAt(player.transform.position, PowerUpType.PowerSurge, hasEnteredArena: true), Is.True);
                CoopPowerUpPickup surgeOrb = FindActiveOrb(powerUpMgr, PowerUpType.PowerSurge);
                Assert.That(surgeOrb, Is.Not.Null);
                Assert.That(surgeOrb.TryInteract(match, player), Is.True);
                activatedPowerUps.Add(PowerUpType.PowerSurge);
                Assert.That(powerUpMgr.IsPowerSurgeActive, Is.True);

                Time.timeScale = 8f;
                float trapExpiryWait = 0f;
                while (electricTrap.State == ArenaTrapState.Active && trapExpiryWait < 3.5f)
                {
                    player.RegenerateHealth(100f);
                    yield return null;
                    trapExpiryWait += Time.unscaledDeltaTime;
                }
                Time.timeScale = 1f;
                Assert.That(powerUpMgr.IsPowerSurgeActive, Is.True, "PowerSurge must still be active when 18s ElectricFenceTrap expires.");
                Assert.That(electricTrap.State, Is.EqualTo(ArenaTrapState.Idle),
                    "PowerSurge active-trap expiry must transition ElectricFenceTrap straight to Idle.");
                Assert.That(electricTrap.StateRemainingSeconds, Is.EqualTo(0f).Within(0.001f));

                // =========================================================================
                // PHASE D: Drain current wave & Drive Full Wave -> Wave 15 Progression
                // =========================================================================
                Time.timeScale = 20f;

                void DrainWaveLoopStep(int activeWave)
                {
                    for (int i = match.ActiveAgents.Count - 1; i >= 0; i--)
                    {
                        CoopZombieAgent existingAgent = match.ActiveAgents[i];
                        if (existingAgent == null || existingAgent.IsDead)
                            continue;
                        ProcessZombieForPlaythrough(existingAgent, activeWave);
                    }
                }

                // Finish whichever wave (Wave 1 or Wave 2) is currently active after Phase C
                if (match.Phase != MatchPhase.Intermission)
                {
                    int curWave = match.CurrentWave;
                    if (curWave % 5 == 0 && match.Phase == MatchPhase.BlackoutWave)
                        blackoutWavesObserved++;

                    int guard = 0;
                    while (match.Phase != MatchPhase.Intermission && guard++ < 800)
                    {
                        DrainWaveLoopStep(curWave);
                        if (match.Phase == MatchPhase.Intermission)
                            break;

                        if (match.WaveDirector.TrySpawnNext(out int eid, out QueuedZombieEntry entry))
                        {
                            ZombieArchetypeSpec spec = match.Catalog.Zombies[entry.Archetype];
                            var zGo = new GameObject($"Playthrough_W{curWave}_{entry.Archetype}_{eid}");
                            zGo.transform.position = new Vector3(0f, 0.05f, -2f);
                            zGo.AddComponent<ZombieHealth>();
                            zGo.AddComponent<ZombieDismemberment>();
                            var zAgent = zGo.AddComponent<CoopZombieAgent>();
                            zGo.AddComponent<ZombieRuntimeAdapter>();
                            zGo.AddComponent<CoopDismembermentBridge>();
                            zGo.AddComponent<CoopArchetypeBehaviors>();
                            if (entry.Archetype == ZombieArchetype.Stalker)
                                zGo.AddComponent<CoopAuditoryMemoryBridge>();
                            if (entry.Archetype == ZombieArchetype.SignalHusk)
                                zGo.AddComponent<CoopSignalHuskBossController>();

                            float maxHp = entry.OriginalMaxHealth > 0f ? entry.OriginalMaxHealth : entry.InitialHealth;
                            zAgent.Initialize(eid, entry.Archetype, maxHp, spec, match, null, player.transform, match.ThemeCatalog, entry.InitialHealth);
                            match.RegisterDynamicAgent(zAgent);
                            ProcessZombieForPlaythrough(zAgent, curWave);
                        }

                        if ((guard % 25) == 0)
                            yield return null;
                    }
                    Assert.That(match.Phase, Is.EqualTo(MatchPhase.Intermission));
                }

                for (int wave = match.CurrentWave + 1; wave <= 15; wave++)
                {
                    player.RegenerateHealth(100f);

                    if (match.Phase == MatchPhase.Intermission)
                    {
                        match.WaveDirector.BeginNextWave();
                        match.PowerUpManager?.OnNewWave();
                    }

                    Assert.That(match.CurrentWave, Is.EqualTo(wave));
                    if (wave % 5 == 0)
                    {
                        Assert.That(match.Phase, Is.EqualTo(MatchPhase.BlackoutWave));
                        blackoutWavesObserved++;
                    }

                    int salvageBeforeWave = match.GetLocalLedger().Salvage;
                    int safetyFrames = 0;

                    while (match.Phase != MatchPhase.Intermission && safetyFrames++ < 800)
                    {
                        DrainWaveLoopStep(wave);
                        if (match.Phase == MatchPhase.Intermission)
                            break;

                        if (match.WaveDirector.TrySpawnNext(out int eid, out QueuedZombieEntry entry))
                        {
                            ZombieArchetypeSpec spec = match.Catalog.Zombies[entry.Archetype];
                            var zGo = new GameObject($"Playthrough_W{wave}_{entry.Archetype}_{eid}");
                            zGo.transform.position = new Vector3(0f, 0.05f, -2f);
                            zGo.AddComponent<ZombieHealth>();
                            zGo.AddComponent<ZombieDismemberment>();
                            var zAgent = zGo.AddComponent<CoopZombieAgent>();
                            zGo.AddComponent<ZombieRuntimeAdapter>();
                            zGo.AddComponent<CoopDismembermentBridge>();
                            zGo.AddComponent<CoopArchetypeBehaviors>();
                            if (entry.Archetype == ZombieArchetype.Stalker)
                                zGo.AddComponent<CoopAuditoryMemoryBridge>();
                            if (entry.Archetype == ZombieArchetype.SignalHusk)
                                zGo.AddComponent<CoopSignalHuskBossController>();

                            float maxHp = entry.OriginalMaxHealth > 0f ? entry.OriginalMaxHealth : entry.InitialHealth;
                            zAgent.Initialize(eid, entry.Archetype, maxHp, spec, match, null, player.transform, match.ThemeCatalog, entry.InitialHealth);
                            match.RegisterDynamicAgent(zAgent);
                            ProcessZombieForPlaythrough(zAgent, wave);
                        }

                        if ((safetyFrames % 25) == 0)
                            yield return null;
                    }

                    Assert.That(match.Phase, Is.EqualTo(MatchPhase.Intermission),
                        $"Wave {wave} must clear cleanly into Intermission without softlock.");

                    if (wave % 5 == 0)
                    {
                        Assert.That(match.GetLocalLedger().Salvage, Is.GreaterThanOrEqualTo(salvageBeforeWave + WaveDirectorDomain.BlackoutBonusSalvage),
                            $"Blackout Wave {wave} must grant +{WaveDirectorDomain.BlackoutBonusSalvage} Salvage.");
                    }

                    yield return null;
                }

                Time.timeScale = 1f;

                // Explicitly verify pickup & real gameplay effect of all 5 Power-Up orbs on Ash Creek interior NavMesh
                // 1. MaxAmmo
                Assert.That(player.Loadout.TryConsumeRound(), Is.True);
                match.Escrow.TryConsumeNoiseDecoy(new CommandId(0, ++_grantCmdSeq), match.LocalPlayerId);
                Assert.That(powerUpMgr.TrySpawnPowerUpAt(player.transform.position + Vector3.forward * 2.0f, PowerUpType.MaxAmmo, true), Is.True);
                VerifyAllActiveOrbsOnInteriorNavMesh(collectOrbs: true);
                Assert.That(player.Loadout.ActiveSlot.AmmoInMag, Is.EqualTo(player.Loadout.ActiveSlot.EffectiveMagazineSize));
                Assert.That(match.GetLocalLedger().NoiseDecoyCharges, Is.EqualTo(BalanceCatalog.NoiseDecoyMaxCharges));

                // 2. DoubleSignal
                Assert.That(powerUpMgr.TrySpawnPowerUpAt(player.transform.position + Vector3.forward * 2.0f, PowerUpType.DoubleSignal, true), Is.True);
                VerifyAllActiveOrbsOnInteriorNavMesh(collectOrbs: true);
                Assert.That(powerUpMgr.IsDoubleSignalActive, Is.True);

                // 3. Carpenter
                match.DamageBarricade(windows[0].SocketId);
                int spBeforeCarp = match.GetLocalLedger().SignalPoints;
                Assert.That(powerUpMgr.TrySpawnPowerUpAt(player.transform.position + Vector3.forward * 2.0f, PowerUpType.Carpenter, true), Is.True);
                VerifyAllActiveOrbsOnInteriorNavMesh(collectOrbs: true);
                Assert.That(match.GetBarricadePlanks(windows[0].SocketId), Is.EqualTo(BalanceCatalog.MaxBarricadePlanks));
                Assert.That(match.GetLocalLedger().SignalPoints, Is.GreaterThanOrEqualTo(spBeforeCarp + BalanceCatalog.CarpenterRewardSp));

                // 4. InstaDismember
                Assert.That(powerUpMgr.TrySpawnPowerUpAt(player.transform.position + Vector3.forward * 2.0f, PowerUpType.InstaDismember, true), Is.True);
                VerifyAllActiveOrbsOnInteriorNavMesh(collectOrbs: true);
                Assert.That(powerUpMgr.IsInstaDismemberActive, Is.True);

                // 5. PowerSurge already effect-verified in Phase C; assert all 5 activated
                Assert.That(activatedPowerUps.Contains(PowerUpType.MaxAmmo), Is.True);
                Assert.That(activatedPowerUps.Contains(PowerUpType.DoubleSignal), Is.True);
                Assert.That(activatedPowerUps.Contains(PowerUpType.InstaDismember), Is.True);
                Assert.That(activatedPowerUps.Contains(PowerUpType.Carpenter), Is.True);
                Assert.That(activatedPowerUps.Contains(PowerUpType.PowerSurge), Is.True);

                // Verify all 6 archetypes + W10 & W15 SignalHusk + W5/10/15 Blackout + W15 Exfil unlock
                Assert.That(seenArchetypes.Contains(ZombieArchetype.Shambler), Is.True);
                Assert.That(seenArchetypes.Contains(ZombieArchetype.Runner), Is.True);
                Assert.That(seenArchetypes.Contains(ZombieArchetype.Howler), Is.True);
                Assert.That(seenArchetypes.Contains(ZombieArchetype.ArmoredRiot), Is.True);
                Assert.That(seenArchetypes.Contains(ZombieArchetype.Stalker), Is.True);
                Assert.That(seenArchetypes.Contains(ZombieArchetype.SignalHusk), Is.True);
                Assert.That(w10BossIds.Count, Is.EqualTo(1), "Wave 10 must spawn 1 SignalHusk boss.");
                Assert.That(w15BossIds.Count, Is.EqualTo(1), "Wave 15 must spawn 1 SignalHusk boss.");
                Assert.That(blackoutWavesObserved, Is.EqualTo(3), "Waves 5, 10, 15 must all trigger BlackoutWave.");
                Assert.That(verifiedCrawlerAndHeadPop, Is.True, "Crawler conversion + Head-Pop must be verified.");
                Assert.That(verifiedElectricTrapKill, Is.True, "Electric Fence Trap kill must be verified.");
                Assert.That(match.WaveDirector.CanStartExfil, Is.True, "Wave 15 clear must unlock Exfil.");
                Assert.That(exfilRadio.TryInteract(match, player), Is.True, "Exfil Radio must initiate ExfilSiege at Wave 15.");
                Assert.That(match.Phase, Is.EqualTo(MatchPhase.ExfilSiege));

                Assert.That(consoleErrors, Is.Empty,
                    $"Wave 1-15 solo playthrough produced Console errors/exceptions: {string.Join(" | ", consoleErrors)}");
            }
            finally
            {
                Time.timeScale = 1f;
                Application.logMessageReceived -= OnLog;
            }
#endif
        }
    }
}
