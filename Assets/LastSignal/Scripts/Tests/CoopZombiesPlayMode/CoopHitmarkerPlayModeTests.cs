using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopHitmarkerPlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        private sealed class RecordingShotFeedbackSink : MonoBehaviour, ICoopShotFeedbackSink
        {
            public readonly List<HitFeedbackTier> HitTiers = new List<HitFeedbackTier>();
            public readonly List<HitZoneKind> HitZones = new List<HitZoneKind>();
            public readonly List<MechanicalReloadStage> ReloadStages = new List<MechanicalReloadStage>();
            public int FiredCount;
            public int DryFireCount;
            public int EquippedCount;

            public void OnWeaponFired(
                WeaponId weaponId,
                OverclockTier overclockTier,
                Vector3 muzzleOrigin,
                Vector3 shotDirection,
                Vector3 endPoint,
                Transform ejectionPort,
                uint shotId)
            {
                FiredCount++;
            }

            public void OnWeaponHitConfirmed(
                HitFeedbackTier tier,
                HitZoneKind zone,
                Vector3 hitPoint,
                Vector3 hitNormal,
                bool isEnvironment,
                int spDelta,
                OverclockTier overclockTier)
            {
                if (!isEnvironment)
                {
                    HitTiers.Add(tier);
                    HitZones.Add(zone);
                }
            }

            public void OnReloadStageEntered(WeaponId weaponId, MechanicalReloadStage stage, bool isEmptyReload)
            {
                ReloadStages.Add(stage);
            }

            public void OnWeaponDryFire(WeaponId weaponId)
            {
                DryFireCount++;
            }

            public void OnWeaponEquipped(WeaponId weaponId)
            {
                EquippedCount++;
            }
        }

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

        private (CoopZombieMatchController match, CoopPlayerController player, WeaponRuntimeAdapter adapter, Camera cam, RecordingShotFeedbackSink sink)
            CreateHarness()
        {
            var matchGo = new GameObject("TestHitmarkerMatch");
            _spawned.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();

            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorGo.name = "TestHitmarkerFloor";
            _spawned.Add(floorGo);
            floorGo.transform.position = new Vector3(0f, -1.5f, 0f);
            floorGo.transform.localScale = new Vector3(20f, 1f, 20f);

            var playerGo = new GameObject("TestHitmarkerPlayer");
            _spawned.Add(playerGo);
            playerGo.transform.position = Vector3.zero;
            playerGo.AddComponent<CharacterController>();

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            camGo.transform.localRotation = Quaternion.identity;
            var cam = camGo.AddComponent<Camera>();

            var holderGo = new GameObject("WeaponHolder");
            holderGo.transform.SetParent(camGo.transform, false);

            var grip = playerGo.AddComponent<CoopFirstPersonWeaponGrip>();
            var vmCamRig = playerGo.AddComponent<CoopViewModelCameraRig>();
            var adapter = playerGo.AddComponent<WeaponRuntimeAdapter>();
            var sink = playerGo.AddComponent<RecordingShotFeedbackSink>();
            var player = playerGo.AddComponent<CoopPlayerController>();
            player.ConfigureReferences(cam, null, holderGo.transform);
            player.ConfigureViewModelRig(grip, vmCamRig);
            match.ConfigureSceneReferences(null, null, null, player);

            return (match, player, adapter, cam, sink);
        }

        private CoopZombieAgent SpawnZoneZombie(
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

            var torso = GameObject.CreatePrimitive(PrimitiveType.Cube);
            torso.name = "Torso";
            torso.transform.SetParent(zGo.transform, false);
            torso.transform.localPosition = new Vector3(0f, 0.90f, 0f);
            torso.transform.localScale = new Vector3(0.60f, 1.00f, 0.36f);

            var head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.name = "Head";
            head.transform.SetParent(zGo.transform, false);
            head.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            head.transform.localScale = new Vector3(0.36f, 0.36f, 0.36f);

            var agent = zGo.AddComponent<CoopZombieAgent>();
            torso.AddComponent<CoopZombieHitbox>().Bind(agent, HitZoneKind.Torso);
            head.AddComponent<CoopZombieHitbox>().Bind(agent, HitZoneKind.Head);

            ZombieArchetypeSpec spec = match.Catalog.Zombies[archetype];
            agent.Initialize(entityId, archetype, maxHp, spec, match, null, targetPlayer, null);
            return agent;
        }

        [UnityTest]
        public IEnumerator FourHitFeedbackTiers_FirearmAndMelee_ClassifyAndMitigateCorrectly()
        {
            var (match, player, adapter, cam, sink) = CreateHarness();
            yield return null;

            BalanceCatalog catalog = match.Catalog;
            adapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.None, 0);
            adapter.SetAiming(true);

            // 1. Body hit (non-lethal Shambler torso)
            CoopZombieAgent shamblerBody = SpawnZoneZombie(
                "ShamblerBody", new Vector3(0f, 0f, 6f), 501, ZombieArchetype.Shambler, 300f, match, player.transform);
            Physics.SyncTransforms();

            Vector3 torsoOrigin = new Vector3(0f, 0.90f, 0f);
            Assert.That(adapter.TryFire(1u, torsoOrigin, Vector3.forward, out CoopWeaponShotResult bodyShot), Is.True);
            Assert.That(bodyShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.Body));
            Assert.That(bodyShot.HitZone, Is.EqualTo(HitZoneKind.Torso));
            Assert.That(shamblerBody.CurrentHealth, Is.EqualTo(300f - 32f).Within(0.01f));

            // 2. ArmorDeflect (ArmoredRiot torso with 0.40x mitigation)
            UnityEngine.Object.DestroyImmediate(shamblerBody.gameObject);
            CoopZombieAgent riot = SpawnZoneZombie(
                "ArmoredRiot", new Vector3(0f, 0f, 6f), 502, ZombieArchetype.ArmoredRiot, 400f, match, player.transform);
            Physics.SyncTransforms();

            adapter.TickDriver(0.25f, hasQuickHands: false);
            Assert.That(adapter.TryFire(2u, torsoOrigin, Vector3.forward, out CoopWeaponShotResult armorShot), Is.True);
            Assert.That(armorShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.ArmorDeflect));
            int expectedMitigated = Mathf.Max(1, Mathf.RoundToInt(32f * BalanceCatalog.ArmoredRiotTorsoMitigation));
            Assert.That(riot.CurrentHealth, Is.EqualTo(400f - expectedMitigated).Within(0.01f));

            // 3. CriticalHead (non-lethal headshot on Head hitbox)
            UnityEngine.Object.DestroyImmediate(riot.gameObject);
            CoopZombieAgent shamblerHead = SpawnZoneZombie(
                "ShamblerHead", new Vector3(0f, 0f, 6f), 503, ZombieArchetype.Shambler, 300f, match, player.transform);
            Physics.SyncTransforms();

            Vector3 headOrigin = new Vector3(0f, 1.62f, 0f);
            adapter.TickDriver(0.25f, hasQuickHands: false);
            Assert.That(adapter.TryFire(3u, headOrigin, Vector3.forward, out CoopWeaponShotResult headShot), Is.True);
            Assert.That(headShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.CriticalHead));
            Assert.That(headShot.HitZone, Is.EqualTo(HitZoneKind.Head));

            // 4. KillOrDismember (lethal firearm shot)
            CoopZombieAgent weakZombie = SpawnZoneZombie(
                "WeakZombie", new Vector3(0f, 0f, 4f), 504, ZombieArchetype.Shambler, 20f, match, player.transform);
            UnityEngine.Object.DestroyImmediate(shamblerHead.gameObject);
            Physics.SyncTransforms();

            adapter.TickDriver(0.25f, hasQuickHands: false);
            Assert.That(adapter.TryFire(4u, torsoOrigin, Vector3.forward, out CoopWeaponShotResult killShot), Is.True);
            Assert.That(killShot.HitTier, Is.EqualTo(CoopHitFeedbackTier.KillOrDismember));
            Assert.That(weakZombie.IsDead, Is.True);

            // 5. KillOrDismember (lethal quick melee strike)
            CoopZombieAgent meleeTarget = SpawnZoneZombie(
                "MeleeTarget", new Vector3(0f, 0f, 1.2f), 505, ZombieArchetype.Shambler, 100f, match, player.transform);
            Physics.SyncTransforms();

            Assert.That(player.RequestQuickMelee(), Is.True);
            Assert.That(player.StepQuickMelee(0.09f), Is.True);
            Assert.That(meleeTarget.IsDead, Is.True);
            Assert.That(player.LastHitTier, Is.EqualTo(HitFeedbackTier.KillOrDismember));
            Assert.That(player.HitmarkerPresenter.ActiveTier, Is.EqualTo(HitFeedbackTier.KillOrDismember));

            Assert.That(sink.HitTiers, Contains.Item(HitFeedbackTier.Body));
            Assert.That(sink.HitTiers, Contains.Item(HitFeedbackTier.ArmorDeflect));
            Assert.That(sink.HitTiers, Contains.Item(HitFeedbackTier.CriticalHead));
            Assert.That(sink.HitTiers, Contains.Item(HitFeedbackTier.KillOrDismember));
        }

        [UnityTest]
        public IEnumerator DynamicCrosshairBloom_ExpandsOnFireAndSprint_TightensOnAdsAndDeadEye()
        {
            var go = new GameObject("BloomPresenterHost");
            _spawned.Add(go);
            var presenter = go.AddComponent<CoopHitmarkerPresenter>();
            yield return null;

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec carbine = catalog.GetBallistics(new WeaponId("wpn_ar556_carbine"));

            // Steady hipfire
            for (int i = 0; i < 20; i++)
                presenter.TickFeedback(0.05f, carbine, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 0f, isSprinting: false, isGrounded: true);
            float hipGap = presenter.Bloom.GapPixels;

            // Sprint expands bloom
            for (int i = 0; i < 20; i++)
                presenter.TickFeedback(0.05f, carbine, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 7.5f, isSprinting: true, isGrounded: true);
            float sprintGap = presenter.Bloom.GapPixels;
            Assert.That(sprintGap, Is.GreaterThan(hipGap));

            // Fire shot expands bloom further
            presenter.NotifyShotFired(carbine.RecoilPitchDegrees, carbine.HipfireSpreadDegrees, isAiming: false);
            float postShotGap = presenter.Bloom.GapPixels;
            Assert.That(postShotGap, Is.GreaterThan(sprintGap));

            // ADS tightens bloom compared to hipfire
            presenter.ResetAllFeedback();
            for (int i = 0; i < 20; i++)
                presenter.TickFeedback(0.05f, carbine, isAiming: true, hasDeadEye: false, adsAmount01: 1f, horizontalSpeedMps: 0f, isSprinting: false, isGrounded: true);
            float adsSpread = presenter.Bloom.CurrentSpreadDegrees;
            Assert.That(adsSpread, Is.LessThan(carbine.HipfireSpreadDegrees));

            // DeadEye tightens ADS bloom by 0.65x
            for (int i = 0; i < 20; i++)
                presenter.TickFeedback(0.05f, carbine, isAiming: true, hasDeadEye: true, adsAmount01: 1f, horizontalSpeedMps: 0f, isSprinting: false, isGrounded: true);
            float deadEyeAdsSpread = presenter.Bloom.CurrentSpreadDegrees;
            Assert.That(deadEyeAdsSpread, Is.EqualTo(carbine.AdsSpreadDegrees * 0.65f).Within(0.02f));
            Assert.That(deadEyeAdsSpread, Is.LessThan(adsSpread));
        }

        [UnityTest]
        public IEnumerator ColorblindPalettes_ProduceDistinctTierColorsAcrossAllFourModes()
        {
            var go = new GameObject("ColorblindPresenterHost");
            _spawned.Add(go);
            var presenter = go.AddComponent<CoopHitmarkerPresenter>();
            yield return null;

            ColorblindPaletteMode[] modes =
            {
                ColorblindPaletteMode.Default,
                ColorblindPaletteMode.Protanopia,
                ColorblindPaletteMode.Deuteranopia,
                ColorblindPaletteMode.Tritanopia
            };

            HitFeedbackTier[] tiers =
            {
                HitFeedbackTier.Body,
                HitFeedbackTier.ArmorDeflect,
                HitFeedbackTier.CriticalHead,
                HitFeedbackTier.KillOrDismember
            };

            for (int m = 0; m < modes.Length; m++)
            {
                presenter.SetColorblindMode(modes[m]);
                var seenColors = new Color[tiers.Length];
                for (int t = 0; t < tiers.Length; t++)
                {
                    presenter.NotifyHit(tiers[t]);
                    seenColors[t] = presenter.GetActiveDisplayColor();
                    Assert.That(seenColors[t].a, Is.GreaterThan(0.5f));
                }

                for (int i = 0; i < seenColors.Length; i++)
                {
                    for (int j = i + 1; j < seenColors.Length; j++)
                    {
                        float distSq =
                            (seenColors[i].r - seenColors[j].r) * (seenColors[i].r - seenColors[j].r) +
                            (seenColors[i].g - seenColors[j].g) * (seenColors[i].g - seenColors[j].g) +
                            (seenColors[i].b - seenColors[j].b) * (seenColors[i].b - seenColors[j].b);
                        Assert.That(distSq, Is.GreaterThan(0.05f),
                            $"Palette {modes[m]} tiers {tiers[i]} and {tiers[j]} must remain visually distinct.");
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator FloatingSpToasts_PoolClampsCapacityAndExpiresCleanly()
        {
            var go = new GameObject("SpToastHost");
            _spawned.Add(go);
            var presenter = go.AddComponent<CoopHitmarkerPresenter>();
            yield return null;

            Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(10), Is.EqualTo("+10 SP"));
            Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(100), Is.EqualTo("+100 SP"));
            Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(130), Is.EqualTo("+130 SP"));

            presenter.NotifySpAwarded(10, HitFeedbackTier.Body);
            presenter.NotifySpAwarded(100, HitFeedbackTier.CriticalHead);
            presenter.NotifySpAwarded(130, HitFeedbackTier.KillOrDismember);
            Assert.That(presenter.ToastBuffer.ActiveCount, Is.EqualTo(3));

            for (int i = 0; i < 17; i++)
                presenter.NotifySpAwarded(60, HitFeedbackTier.Body);

            Assert.That(presenter.ToastBuffer.ActiveCount, Is.EqualTo(FloatingSpToastBuffer.DefaultCapacity));
            Assert.That(presenter.ToastBuffer.EvictionCount, Is.EqualTo(4));

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec m9 = catalog.GetBallistics(new WeaponId("wpn_m9_9mm"));
            for (int f = 0; f < 65; f++)
                presenter.TickFeedback(0.02f, m9, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 0f, isSprinting: false, isGrounded: true);

            Assert.That(presenter.ToastBuffer.ActiveCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator SteadyState60Frames_HitmarkerAndSpToasts_AllocateZeroBytes()
        {
            var go = new GameObject("GcZeroPresenterHost");
            _spawned.Add(go);
            var presenter = go.AddComponent<CoopHitmarkerPresenter>();
            yield return null;

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec m9 = catalog.GetBallistics(new WeaponId("wpn_m9_9mm"));

            // Warmup JIT & domain state before measuring GC
            for (int w = 0; w < 5; w++)
            {
                presenter.NotifyHit(HitFeedbackTier.Body);
                presenter.NotifySpAwarded(10, HitFeedbackTier.Body);
                presenter.TickFeedback(1f / 60f, m9, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 4f, isSprinting: false, isGrounded: true);
            }
            presenter.ResetAllFeedback();

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if ((f % 10) == 0)
                {
                    presenter.NotifyHit(HitFeedbackTier.CriticalHead);
                    presenter.NotifySpAwarded(100, HitFeedbackTier.CriticalHead);
                }

                presenter.TickFeedback(1f / 60f, m9, isAiming: false, hasDeadEye: false, adsAmount01: 0f, horizontalSpeedMps: 4f, isSprinting: false, isGrounded: true);
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "60 steady-state frames of HitmarkerPresenter.TickFeedback + NotifyHit + NotifySpAwarded must allocate 0 bytes.");
        }

        [UnityTest]
        public IEnumerator PlayerControllerFirearmHit_UpdatesHitmarkerPresenter_AndTracksHeadshotStrictly()
        {
            var (match, player, adapter, cam, sink) = CreateHarness();
            var presenter = player.gameObject.AddComponent<CoopHitmarkerPresenter>();
            player.ConfigureHitmarkerPresenter(presenter);
            yield return null;

            var prevBgBehavior = InputSystem.settings.backgroundBehavior;
#if UNITY_EDITOR
            var prevEditorBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var preExistingMice = new List<Mouse>();
            for (int d = 0; d < InputSystem.devices.Count; d++)
            {
                if (InputSystem.devices[d] is Mouse existingMouse && existingMouse.enabled)
                    preExistingMice.Add(existingMouse);
            }
            for (int d = 0; d < preExistingMice.Count; d++)
                InputSystem.DisableDevice(preExistingMice[d]);

            Keyboard kb = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            kb.MakeCurrent();
            mouse.MakeCurrent();
            try
            {
                player.SetCursorLock(true);
                InputSystem.QueueStateEvent(kb, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left, false));
                yield return null;

                // Body kill (20 HP Shambler aligned so Torso y=0.90 sits at Camera y=1.60)
                CoopZombieAgent bodyTarget = SpawnZoneZombie(
                    "BodyKillTarget", new Vector3(0f, 0.70f, 5f), 601, ZombieArchetype.Shambler, 20f, match, player.transform);
                Physics.SyncTransforms();

                mouse.MakeCurrent();
                player.SetCursorLock(true);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left, true));
                yield return null;

                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left, false));
                yield return null;

                Assert.That(bodyTarget.IsDead, Is.True);
                Assert.That(player.LastHitTier, Is.EqualTo(HitFeedbackTier.KillOrDismember));
                Assert.That(player.LastHitWasHeadshot, Is.False, "Non-headshot body kill must never set LastHitWasHeadshot=true.");
                Assert.That(presenter.ActiveTier, Is.EqualTo(HitFeedbackTier.KillOrDismember));
                Assert.That(presenter.HitmarkerRemainingSeconds, Is.GreaterThan(0f));

                // Headshot hit (align Head local y=1.62 dead-center with camera world Y & ADS to eliminate hipfire spread)
                yield return new WaitForSeconds(0.25f);

                float headSpawnY = cam.transform.position.y - 1.62f;
                CoopZombieAgent headTarget = SpawnZoneZombie(
                    "HeadTarget", new Vector3(0f, headSpawnY, 5f), 602, ZombieArchetype.Shambler, 300f, match, player.transform);
                Physics.SyncTransforms();

                mouse.MakeCurrent();
                player.SetCursorLock(true);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right, true));
                yield return null;

                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right, true).WithButton(MouseButton.Left, true));
                yield return null;

                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right, false).WithButton(MouseButton.Left, false));
                yield return null;

                Assert.That(player.LastHitTier, Is.EqualTo(HitFeedbackTier.CriticalHead));
                Assert.That(player.LastHitWasHeadshot, Is.True);
                Assert.That(presenter.ActiveTier, Is.EqualTo(HitFeedbackTier.CriticalHead));

                // Melee kill must keep LastHitWasHeadshot == false
                CoopZombieAgent meleeTarget = SpawnZoneZombie(
                    "MeleeBodyKillTarget", new Vector3(0f, 0f, 1.2f), 603, ZombieArchetype.Shambler, 80f, match, player.transform);
                Physics.SyncTransforms();
                Assert.That(player.RequestQuickMelee(), Is.True);
                Assert.That(player.StepQuickMelee(0.09f), Is.True);
                Assert.That(meleeTarget.IsDead, Is.True);
                Assert.That(player.LastHitWasHeadshot, Is.False, "Melee kill must never set LastHitWasHeadshot=true.");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(kb);
                for (int d = 0; d < preExistingMice.Count; d++)
                    InputSystem.EnableDevice(preExistingMice[d]);
                InputSystem.settings.backgroundBehavior = prevBgBehavior;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = prevEditorBehavior;
#endif
            }
        }

        [UnityTest]
        public IEnumerator ShotgunMultiPellet_AggregatesSingleHitConfirmedPerShot_WithHighestTier()
        {
            var (match, player, adapter, cam, sink) = CreateHarness();
            yield return null;

            adapter.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);
            adapter.SetAiming(true);

            CoopZombieAgent target = SpawnZoneZombie(
                "ShotgunTarget", new Vector3(0f, 0f, 3.5f), 701, ZombieArchetype.Shambler, 1000f, match, player.transform);
            Physics.SyncTransforms();

            sink.HitTiers.Clear();
            Vector3 torsoOrigin = new Vector3(0f, 0.90f, 0f);
            Assert.That(adapter.TryFire(10u, torsoOrigin, Vector3.forward, out CoopWeaponShotResult shotResult), Is.True);

            Assert.That(shotResult.HitTier, Is.Not.EqualTo(CoopHitFeedbackTier.None));
            Assert.That(sink.HitTiers.Count, Is.EqualTo(1),
                "Multi-pellet shotgun shot must aggregate pellet hits into a single OnWeaponHitConfirmed dispatch per shot.");
            Assert.That(sink.HitTiers[0], Is.EqualTo(shotResult.HitTier.ToDomainTier()));
            Assert.That(target.CurrentHealth, Is.LessThan(1000f));
        }

        [UnityTest]
        public IEnumerator ColorblindMode_PersistsViaPlayerPrefs_AndSpLabelsCacheArbitraryPositiveDeltas()
        {
            PlayerPrefs.DeleteKey(CoopHitmarkerPresenter.ColorblindModePrefKey);
            try
            {
                var go1 = new GameObject("PalettePersist1");
                _spawned.Add(go1);
                var presenter1 = go1.AddComponent<CoopHitmarkerPresenter>();
                yield return null;

                Assert.That(presenter1.PaletteMode, Is.EqualTo(ColorblindPaletteMode.Default));
                Assert.That(presenter1.CycleColorblindMode(), Is.EqualTo(ColorblindPaletteMode.Protanopia));
                presenter1.SetColorblindMode(ColorblindPaletteMode.Tritanopia);
                Assert.That(presenter1.PaletteMode, Is.EqualTo(ColorblindPaletteMode.Tritanopia));

                UnityEngine.Object.DestroyImmediate(go1);

                var go2 = new GameObject("PalettePersist2");
                _spawned.Add(go2);
                var presenter2 = go2.AddComponent<CoopHitmarkerPresenter>();
                yield return null;

                Assert.That(presenter2.PaletteMode, Is.EqualTo(ColorblindPaletteMode.Tritanopia));

                // Pre-cached and unexpected arbitrary positive SP deltas
                Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(5), Is.EqualTo("+5 SP"));
                Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(7), Is.EqualTo("+7 SP"));
                Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(42), Is.EqualTo("+42 SP"));
                Assert.That(CoopHitmarkerPresenter.GetCachedSpToastLabel(1250), Is.EqualTo("+1250 SP"));

                // Repeat lookups for cached arbitrary deltas allocate 0 bytes
                long gcBefore = GC.GetAllocatedBytesForCurrentThread();
                string l1 = CoopHitmarkerPresenter.GetCachedSpToastLabel(42);
                string l2 = CoopHitmarkerPresenter.GetCachedSpToastLabel(1250);
                long gcAfter = GC.GetAllocatedBytesForCurrentThread();
                Assert.That(l1, Is.EqualTo("+42 SP"));
                Assert.That(l2, Is.EqualTo("+1250 SP"));
                Assert.That(gcAfter - gcBefore, Is.EqualTo(0L));
            }
            finally
            {
                PlayerPrefs.DeleteKey(CoopHitmarkerPresenter.ColorblindModePrefKey);
            }
        }

        [UnityTest]
        public IEnumerator HudSpAwardedSubscription_PushesFloatingSpToastToPresenter()
        {
            var (match, player, adapter, cam, sink) = CreateHarness();
            var presenter = player.gameObject.AddComponent<CoopHitmarkerPresenter>();
            player.ConfigureHitmarkerPresenter(presenter);

            var hudGo = new GameObject("TestZombiesHud");
            _spawned.Add(hudGo);
            var hud = hudGo.AddComponent<CoopZombiesHud>();
            hud.ConfigureReferences(match, player, presenter);
            yield return null;

            CoopZombieAgent zombie = SpawnZoneZombie(
                "HudToastZombie", new Vector3(0f, 0f, 5f), 801, ZombieArchetype.Shambler, 200f, match, player.transform);
            Physics.SyncTransforms();

            adapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.None, 0);
            adapter.SetAiming(true);
            Assert.That(adapter.TryFire(1u, new Vector3(0f, 0.90f, 0f), Vector3.forward, out _), Is.True);

            Assert.That(presenter.ActiveSpToastCount, Is.GreaterThan(0));
            Assert.That(presenter.ToastBuffer.ActiveCount, Is.GreaterThan(0));
        }
    }
}
