using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopMeleePlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private (CoopZombieMatchController match, CoopPlayerController player, WeaponRuntimeAdapter adapter, Camera cam) CreateTestHarness()
        {
            var matchGo = new GameObject("TestMeleeMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var playerGo = new GameObject("TestMeleePlayer");
            _spawned.Add(playerGo);
            playerGo.transform.position = Vector3.zero;
            playerGo.AddComponent<CharacterController>();

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            camGo.transform.localRotation = Quaternion.identity;
            var cam = camGo.AddComponent<Camera>();

            var holderGo = new GameObject("WeaponHolder");
            holderGo.transform.SetParent(camGo.transform, false);

            var vmCamRig = playerGo.AddComponent<CoopViewModelCameraRig>();
            var grip = playerGo.AddComponent<CoopFirstPersonWeaponGrip>();
            var crowbar = playerGo.AddComponent<CoopCrowbarSwingPresenter>();
            var adapter = playerGo.AddComponent<WeaponRuntimeAdapter>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, holderGo.transform);
            player.ConfigureViewModelRig(grip, vmCamRig);
            match.ConfigureSceneReferences(null, null, null, player);

            return (match, player, adapter, cam);
        }

        private CoopZombieAgent SpawnZombie(
            string name,
            Vector3 position,
            int entityId,
            ZombieArchetype archetype,
            float maxHp,
            CoopZombieMatchController match,
            Transform targetPlayer)
        {
            var zGo = new GameObject(name);
            _spawned.Add(zGo);
            zGo.transform.position = position;
            var agent = zGo.AddComponent<CoopZombieAgent>();
            var spec = new ZombieArchetypeSpec(archetype, 1, 1f, 1.8f, 25, 0f, 60, 0f, 0);
            agent.Initialize(entityId, archetype, maxHp, spec, match, null, targetPlayer, null);
            return agent;
        }

        [UnityTest]
        public IEnumerator QuickMelee_KillsZombieIn18mForwardCone_Awards130Sp_AndIgnoresBehindOrOutOfRange()
        {
            var (match, player, _, _) = CreateTestHarness();
            yield return null;

            CoopZombieAgent frontTarget = SpawnZombie("FrontZombie", new Vector3(0f, 0f, 1.25f), 101, ZombieArchetype.Shambler, 100f, match, player.transform);
            CoopZombieAgent behindTarget = SpawnZombie("BehindZombie", new Vector3(0f, 0f, -1.0f), 102, ZombieArchetype.Shambler, 100f, match, player.transform);
            CoopZombieAgent farTarget = SpawnZombie("FarZombie", new Vector3(0f, 0f, 2.60f), 103, ZombieArchetype.Shambler, 100f, match, player.transform);
            CoopZombieAgent blockedTarget = SpawnZombie("WallBlockedZombie", new Vector3(1.1f, 0f, 1.1f), 104, ZombieArchetype.Shambler, 100f, match, player.transform);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(wall);
            wall.transform.position = new Vector3(0.75f, 1.0f, 0.75f);
            wall.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
            wall.transform.localScale = new Vector3(1.4f, 2.4f, 0.2f);
            Physics.SyncTransforms();

            int spBefore = match.GetLocalLedger().SignalPoints;
            bool swung = player.RequestQuickMelee();

            Assert.That(swung, Is.True);
            Assert.That(frontTarget.IsDead, Is.False, "Damage must wait until Windup (0.08s) reaches the Active strike window.");
            Assert.That(player.StepQuickMelee(0.09f), Is.True, "Entering Active phase at 0.09s must trigger the strike once.");

            Assert.That(player.LastMeleeResult.Hit, Is.True);
            Assert.That(player.LastMeleeResult.IsKill, Is.True);
            Assert.That(frontTarget.IsDead, Is.True, $"Front zombie (Id=101) inside 1.8m forward cone must be killed. Actual ZombieId={player.LastMeleeResult.ZombieId}.");
            Assert.That(behindTarget.IsDead, Is.False, "Zombie behind player must not be hit.");
            Assert.That(farTarget.IsDead, Is.False, "Zombie beyond 1.8m range must not be hit.");
            Assert.That(blockedTarget.IsDead, Is.False, "Zombie behind wall blocker must not be hit.");
            Assert.That(match.GetLocalLedger().SignalPoints, Is.EqualTo(spBefore + BalanceCatalog.MeleeKillSpReward),
                "Fatal melee strike must award +130 SP via CoopEconomyEscrow.");
        }

        [UnityTest]
        public IEnumerator QuickMelee_SurvivingZombieAndAdjacentConeZombie_ReceiveEmergencyShoveStagger_WhileBossResists()
        {
            var (match, player, _, _) = CreateTestHarness();
            yield return null;

            CoopZombieAgent primaryTank = SpawnZombie("PrimaryTank", new Vector3(0f, 0f, 1.00f), 201, ZombieArchetype.Shambler, 400f, match, player.transform);
            CoopZombieAgent adjacent = SpawnZombie("AdjacentZombie", new Vector3(0.45f, 0f, 1.35f), 202, ZombieArchetype.Shambler, 400f, match, player.transform);
            CoopZombieAgent boss = SpawnZombie("BossHusk", new Vector3(-0.45f, 0f, 1.55f), 203, ZombieArchetype.SignalHusk, 2000f, match, player.transform);
            Physics.SyncTransforms();

            bool swung = player.RequestQuickMelee();

            Assert.That(swung, Is.True);
            Assert.That(primaryTank.IsStaggered, Is.False, "Shove must wait until Active strike window.");
            Assert.That(player.StepQuickMelee(0.09f), Is.True);

            Assert.That(player.LastMeleeResult.Hit, Is.True);
            Assert.That(player.LastMeleeResult.IsKill, Is.False);
            Assert.That(primaryTank.CurrentHealth, Is.EqualTo(400f - BalanceCatalog.QuickMeleeDamage).Within(0.01f));
            Assert.That(primaryTank.IsStaggered, Is.True, "Surviving primary melee target must enter shove stagger.");
            Assert.That(adjacent.IsStaggered, Is.True, "Adjacent zombie inside forward cone must receive emergency shove stagger.");
            Assert.That(adjacent.CurrentHealth, Is.EqualTo(400f).Within(0.01f), "Secondary shoved zombie does not take primary strike damage.");
            Assert.That(boss.IsStaggered, Is.False, "SignalHusk boss must resist emergency shove stagger.");
            Assert.That(player.LastMeleeResult.ShoveTargetCount, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator QuickMelee_Enforces075sCooldown_Spends25Stamina_AndBlocksWhenInsufficientStamina()
        {
            var (_, player, _, _) = CreateTestHarness();
            yield return null;

            Assert.That(player.Stamina.CurrentStamina, Is.EqualTo(100f).Within(0.01f));
            Assert.That(player.RequestQuickMelee(), Is.True);
            Assert.That(player.Stamina.CurrentStamina, Is.EqualTo(75f).Within(0.01f));
            Assert.That(player.MeleeCooldownRemaining, Is.EqualTo(0.75f).Within(0.001f));

            // Cooldown blocks immediate second swing
            Assert.That(player.RequestQuickMelee(), Is.False);
            Assert.That(player.Stamina.CurrentStamina, Is.EqualTo(75f).Within(0.01f));

            // Advance past 0.75s cooldown, then drain stamina below 25
            player.QuickMeleeState.Tick(0.75f);
            player.Stamina.Restore(20f);
            Assert.That(player.RequestQuickMelee(), Is.False, "Insufficient stamina (< 25) must reject quick-melee.");

            // Restore exact 25 stamina -> succeeds and exhausts
            player.Stamina.Restore(25f);
            Assert.That(player.RequestQuickMelee(), Is.True);
            Assert.That(player.Stamina.CurrentStamina, Is.EqualTo(0f).Within(0.01f));
            Assert.That(player.Stamina.IsExhausted, Is.True);
        }

        [UnityTest]
        public IEnumerator QuickMelee_InterruptsActiveReload_PreservingStage2MagOut_AndAnimatesCrowbarPresenter()
        {
            var (_, player, adapter, _) = CreateTestHarness();
            yield return null;

            for (int i = 0; i < 15; i++)
                Assert.That(player.Loadout.TryConsumeRound(), Is.True);

            adapter.BeginOrResumeReload(hasQuickHands: false);
            adapter.TickDriver(0.55f, hasQuickHands: false);
            Assert.That(adapter.IsReloading, Is.True);
            Assert.That(player.Loadout.ActiveSlot.SavedReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut));

            Assert.That(player.RequestQuickMelee(), Is.True);
            Assert.That(adapter.IsReloading, Is.False);
            Assert.That(player.Loadout.ActiveSlot.SavedReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut),
                "Quick-melee interrupt must preserve Stage2_MagOut.");
            Assert.That(player.IsQuickMeleeSwinging, Is.True);
            Assert.That(player.CanSwapWeapon, Is.False, "Weapon swap must lock during quick-melee swing.");
            Assert.That(player.IsAiming, Is.False, "ADS must stay locked off during quick-melee swing.");
            Assert.That(player.TrySwitchSlot(1), Is.False, "TrySwitchSlot must be rejected while swinging.");
            Assert.That(player.CrowbarPresenter.IsSwinging, Is.True);
            Assert.That(player.CrowbarPresenter.CrowbarViewModel.activeSelf, Is.True);
            Assert.That(player.CurrentViewModel.activeSelf, Is.False);

            player.StepQuickMelee(CoopQuickMeleeState.VisualSwingSeconds + 0.05f);
            Assert.That(player.IsQuickMeleeSwinging, Is.False);
            Assert.That(player.CanSwapWeapon, Is.True, "Weapon swap must unlock once visual swing completes.");
            Assert.That(player.CrowbarPresenter.IsSwinging, Is.False);
            Assert.That(player.CrowbarPresenter.CrowbarViewModel.activeSelf, Is.False);
            Assert.That(player.CurrentViewModel.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator QuickMelee_60ConsecutiveConeSweeps_AllocateZeroBytes()
        {
            var (_, player, _, cam) = CreateTestHarness();
            yield return null;

            SpawnZombie("ZeroAllocDummyA", new Vector3(0f, 0f, 1.2f), 301, ZombieArchetype.Shambler, 1_000_000f, null, player.transform);
            SpawnZombie("ZeroAllocDummyB", new Vector3(0.4f, 0f, 1.3f), 302, ZombieArchetype.Shambler, 1_000_000f, null, player.transform);

            var resolver = new CoopQuickMeleeResolver();
            Vector3 origin = cam.transform.position;
            Vector3 dir = cam.transform.forward;

            // Warm up
            for (int i = 0; i < 5; i++)
            {
                resolver.ResolveConeStrike(
                    origin, dir,
                    BalanceCatalog.QuickMeleeRangeMeters,
                    BalanceCatalog.QuickMeleeConeMinDot,
                    1, 0f,
                    CoopBallisticsResolver.DefaultSafeHitMask,
                    player.transform,
                    player,
                    player.gameObject,
                    out _);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                resolver.ResolveConeStrike(
                    origin, dir,
                    BalanceCatalog.QuickMeleeRangeMeters,
                    BalanceCatalog.QuickMeleeConeMinDot,
                    1, 0f,
                    CoopBallisticsResolver.DefaultSafeHitMask,
                    player.transform,
                    player,
                    player.gameObject,
                    out _);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopQuickMeleeResolver.ResolveConeStrike must allocate 0 B across 60 consecutive sweeps.");
        }

        [UnityTest]
        public IEnumerator QuickMelee_TriggersFeedbackSink_CameraPunch_AndCancelsPendingStrikeWhenDowned()
        {
            var (match, player, _, _) = CreateTestHarness();
            var spy = new SpyFeedbackSink();
            player.SetFeedbackSink(spy);
            yield return null;

            CoopZombieAgent zombie = SpawnZombie("FeedbackTarget", new Vector3(0f, 0f, 1.20f), 401, ZombieArchetype.Shambler, 100f, match, player.transform);
            CoopZombieAgent backup = SpawnZombie("WindupCancelTarget", new Vector3(0.1f, 0f, 1.25f), 402, ZombieArchetype.Shambler, 100f, match, player.transform);
            Physics.SyncTransforms();

            Assert.That(player.RequestQuickMelee(), Is.True);
            Assert.That(spy.SwingCount, Is.EqualTo(1));
            Assert.That(spy.ImpactCount, Is.EqualTo(0), "Impact feedback must wait until Active strike window.");

            player.StepQuickMelee(0.09f);
            Assert.That(spy.ImpactCount, Is.EqualTo(1));
            Assert.That(spy.LastImpactWasKill, Is.True);
            Assert.That(player.CameraPunchPitch, Is.GreaterThan(0f));
            Assert.That(player.CameraPunchRoll, Is.Not.EqualTo(0f));
            Assert.That(zombie.IsDead, Is.True);

            // Finish cooldown and verify low stamina rejection telemetry
            player.QuickMeleeState.Tick(0.75f);
            player.Stamina.Restore(10f);
            Assert.That(player.RequestQuickMelee(), Is.False);
            Assert.That(spy.RejectedLowStaminaCount, Is.EqualTo(1));

            // Restore stamina, start swing, cancel during windup -> zero phantom strike on StepQuickMelee
            player.Stamina.Restore(100f);
            Assert.That(player.RequestQuickMelee(), Is.True);
            Assert.That(spy.SwingCount, Is.EqualTo(2));
            player.CrowbarPresenter.CancelSwing(player.CurrentViewModel);
            player.QuickMeleeState.CancelVisual();
            Assert.That(player.StepQuickMelee(0.12f), Is.False);
            Assert.That(backup.IsDead, Is.False, "Canceled windup must never apply delayed strike damage.");
            Assert.That(spy.ImpactCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator QuickMelee_RealCrowbarPrefab_LoadsImportedMesh_OnLayer29_WithoutColliders()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = UnityEditor.AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null, "CoopPolygonThemeCatalog.asset must exist.");

            GameObject prefab = catalog.GetWeaponViewModel(new WeaponId(BalanceCatalog.QuickMeleeWeaponId));
            Assert.That(prefab, Is.Not.Null, "Catalog must resolve wpn_crowbar_melee prefab.");

            var playerGo = new GameObject("TestCrowbarLayerPlayer");
            _spawned.Add(playerGo);
            var holder = new GameObject("Holder");
            holder.transform.SetParent(playerGo.transform, false);
            var presenter = playerGo.AddComponent<CoopCrowbarSwingPresenter>();
            presenter.Initialize(holder.transform, catalog);
            yield return null;

            GameObject vm = presenter.CrowbarViewModel;
            Assert.That(vm, Is.Not.Null);
            MeshFilter[] filters = vm.GetComponentsInChildren<MeshFilter>(true);
            Assert.That(filters.Length, Is.GreaterThanOrEqualTo(1));

            bool hasRealMesh = false;
            for (int i = 0; i < filters.Length; i++)
            {
                if (filters[i].sharedMesh != null && filters[i].sharedMesh.name != "Cube")
                    hasRealMesh = true;
            }
            Assert.That(hasRealMesh, Is.True, "VM_Crowbar_Proxy must contain imported CrowbarLowPoly mesh rather than Cube primitive.");
            Assert.That(vm.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(0), "Viewmodel must strip all colliders.");

            Transform[] allTransforms = vm.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Assert.That(allTransforms[i].gameObject.layer, Is.EqualTo(CoopWeaponViewModelRig.ViewModelLayer),
                    $"All crowbar viewmodel children must be on Layer 29 ({allTransforms[i].name}).");
            }
#else
            yield break;
#endif
        }

        private sealed class SpyFeedbackSink : ICoopCombatFeedbackSink
        {
            public int SwingCount;
            public int ImpactCount;
            public int RejectedLowStaminaCount;
            public bool LastImpactWasKill;

            public void OnQuickMeleeSwing(Vector3 origin) => SwingCount++;

            public void OnQuickMeleeImpact(Vector3 hitPoint, bool isKill, int shoveTargetCount)
            {
                ImpactCount++;
                LastImpactWasKill = isKill;
            }

            public void OnQuickMeleeRejected(bool insufficientStamina)
            {
                if (insufficientStamina)
                    RejectedLowStaminaCount++;
            }
        }
    }
}
