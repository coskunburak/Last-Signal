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
    public sealed class CoopAudioPriorityPlayModeTests
    {
        private readonly List<UnityEngine.Object> _spawned = new List<UnityEngine.Object>();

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

        private AudioClip CreateSilentClip(string name, float durationSeconds = 0.25f)
        {
            int sampleRate = 22050;
            int samples = Mathf.Max(256, Mathf.RoundToInt(sampleRate * durationSeconds));
            AudioClip clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            _spawned.Add(clip);
            return clip;
        }

        private CoopAudioCatalogAsset CreateTestCatalog()
        {
            CoopAudioCatalogAsset catalog = ScriptableObject.CreateInstance<CoopAudioCatalogAsset>();
            _spawned.Add(catalog);

            AudioClip punch = CreateSilentClip("TestPunch", 0.25f);
            AudioClip tail = CreateSilentClip("TestTail", 0.45f);
            AudioClip reloadStart = CreateSilentClip("TestReloadStart", 0.20f);
            AudioClip reloadMagOut = CreateSilentClip("TestReloadMagOut", 0.20f);
            AudioClip reloadMagIn = CreateSilentClip("TestReloadMagIn", 0.20f);
            AudioClip reloadChamber = CreateSilentClip("TestReloadChamber", 0.20f);
            AudioClip equip = CreateSilentClip("TestEquip", 0.20f);
            AudioClip dry = CreateSilentClip("TestDryFire", 0.15f);

            catalog.Weapons = new[]
            {
                new CoopAudioCatalogAsset.WeaponAudioProfile
                {
                    WeaponId = "wpn_ar556_carbine",
                    BasePitch = 1.0f,
                    FirePunchClips = new[] { punch },
                    FireTailClips = new[] { tail },
                    ReloadStartClips = new[] { reloadStart },
                    ReloadMagOutClips = new[] { reloadMagOut },
                    ReloadMagInClips = new[] { reloadMagIn },
                    ReloadChamberClips = new[] { reloadChamber },
                    EquipClips = new[] { equip },
                    DryFireClips = new[] { dry }
                }
            };

            catalog.HitBodyClips = new[] { CreateSilentClip("HitBodyClip", 0.12f) };
            catalog.HitArmorClips = new[] { CreateSilentClip("HitArmorClip", 0.12f) };
            catalog.HitCriticalClips = new[] { CreateSilentClip("HitCriticalClip", 0.12f) };
            catalog.HitKillClips = new[] { CreateSilentClip("HitKillClip", 0.14f) };

            catalog.DefaultFootstepClips = new[] { CreateSilentClip("StepDefault", 0.18f) };
            catalog.AsphaltFootstepClips = new[] { CreateSilentClip("StepAsphalt", 0.18f) };
            catalog.ConcreteFootstepClips = new[] { CreateSilentClip("StepConcrete", 0.18f) };
            catalog.WoodFootstepClips = new[] { CreateSilentClip("StepWood", 0.18f) };
            catalog.MetalFootstepClips = new[] { CreateSilentClip("StepMetal", 0.18f) };

            return catalog;
        }

        private (CoopPriorityAudioDirector director, GameObject host, Transform listener) CreateDirectorHost(CoopAudioCatalogAsset catalog = null)
        {
            var listenerGo = new GameObject("TestAudioListener");
            _spawned.Add(listenerGo);
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
                listenerGo.AddComponent<AudioListener>();

            var host = new GameObject("TestAudioDirector");
            _spawned.Add(host);

            var director = host.AddComponent<CoopPriorityAudioDirector>();
            director.Configure(catalog, listenerGo.transform);
            return (director, host, listenerGo.transform);
        }

        [UnityTest]
        public IEnumerator FourPlayerFullAutoSaturation_NeverDropsTier1_AndDucksWeaponsAndAmbience()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, _, _) = CreateDirectorHost(catalog);
            yield return null;

            AudioClip threatClip = CreateSilentClip("HowlerScream", 1.2f);
            AudioClip shotClip = CreateSilentClip("AutoShot", 0.8f);
            AudioClip ambClip = CreateSilentClip("NightWind", 2.0f);

            const float baseAmbVol = 0.80f;
            const float baseWpnVol = 0.90f;

            Assert.That(director.PlayClip(AudioPriorityTier.AmbienceFoley, ambClip, Vector3.zero, false, baseAmbVol, 1f, 0f, 2.0f, "NightLoop"), Is.True);
            int ambSlot = director.LastPlayedSlotIndex;

            // Saturate Tier 3 WeaponsPlayer (budget = 20) with 44 rapid 4-player full-auto shots
            int lastWeaponSlot = -1;
            for (int i = 0; i < 44; i++)
            {
                bool played = director.PlayClip(
                    AudioPriorityTier.WeaponsPlayer,
                    shotClip,
                    new Vector3(i * 0.25f, 1.5f, 2f),
                    spatial: true,
                    baseVolume: baseWpnVol,
                    basePitch: 1f,
                    pitchVariation: 0.04f,
                    fallbackDurationSeconds: 0.8f,
                    cueKey: "WeaponPunch");
                Assert.That(played, Is.True);
                lastWeaponSlot = director.LastPlayedSlotIndex;
                director.StepSimulation(0.01f);
            }

            Assert.That(director.Allocator.GetActiveCount(AudioPriorityTier.WeaponsPlayer), Is.EqualTo(20));
            Assert.That(director.Allocator.GetDroppedCount(AudioPriorityTier.WeaponsPlayer), Is.EqualTo(24),
                "44 sustained Tier 3 shots over 20-voice partition must steal 24 oldest Tier 3 voices.");

            // Fire Tier 1 ThreatCritical cues under full Tier 3 saturation
            for (int i = 0; i < 6; i++)
            {
                bool threatPlayed = director.PlayClip(
                    AudioPriorityTier.ThreatCritical,
                    threatClip,
                    new Vector3(0f, 1.5f, 12f),
                    spatial: true,
                    baseVolume: 1.0f,
                    basePitch: 1f,
                    pitchVariation: 0.04f,
                    fallbackDurationSeconds: 1.2f,
                    cueKey: "HowlerScream");
                Assert.That(threatPlayed, Is.True);
            }

            director.StepSimulation(0.016f);

            Assert.That(director.Allocator.GetDroppedCount(AudioPriorityTier.ThreatCritical), Is.EqualTo(0),
                "Tier 1 ThreatCritical cues must never be dropped under 4P weapon saturation.");
            Assert.That(director.Allocator.GetActiveCount(AudioPriorityTier.ThreatCritical), Is.EqualTo(6));
            Assert.That(director.Allocator.IsThreatDuckingActive, Is.True);

            float expectedAmbVol = baseAmbVol * AudioBusPriorityConfig.DbToLinearGain(-6.0f);
            float expectedWpnVol = baseWpnVol * AudioBusPriorityConfig.DbToLinearGain(-2.0f);

            Assert.That(director.GetSlotSource(ambSlot).volume, Is.EqualTo(expectedAmbVol).Within(0.01f),
                "Tier 5 ambience/foley must duck by -6 dB during active ThreatCritical.");
            Assert.That(director.GetSlotSource(lastWeaponSlot).volume, Is.EqualTo(expectedWpnVol).Within(0.01f),
                "Tier 3 player weapons must duck by -2 dB during active ThreatCritical.");
        }

        [UnityTest]
        public IEnumerator WeaponAudioPresenter_LayeredFireAndAllFiveReloadStages_TriggerCleanly()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, host, _) = CreateDirectorHost(catalog);
            var presenter = host.AddComponent<CoopWeaponAudioPresenter>();
            presenter.Configure(director, catalog);
            yield return null;

            var carbine = new WeaponId("wpn_ar556_carbine");

            presenter.OnWeaponFired(carbine, OverclockTier.Tier0, Vector3.zero, Vector3.forward, Vector3.forward * 10f, null, 101u);
            float tier0Pitch = director.LastPlayedPitch;
            Assert.That(presenter.FiredLayerCount, Is.EqualTo(2), "OnWeaponFired must emit both punch and tail layers.");

            presenter.OnWeaponFired(carbine, OverclockTier.Tier3, Vector3.zero, Vector3.forward, Vector3.forward * 10f, null, 102u);
            float tier3Pitch = director.LastPlayedPitch;
            Assert.That(presenter.FiredLayerCount, Is.EqualTo(4));
            Assert.That(tier3Pitch, Is.GreaterThan(tier0Pitch), "Overclock Tier 3 must shift pitch harmonic upward.");

            MechanicalReloadStage[] allStages =
            {
                MechanicalReloadStage.ReserveLocked,
                MechanicalReloadStage.MagOut,
                MechanicalReloadStage.MagIn,
                MechanicalReloadStage.Chambered,
                MechanicalReloadStage.Ready
            };

            for (int i = 0; i < allStages.Length; i++)
            {
                presenter.OnReloadStageEntered(carbine, allStages[i], isEmptyReload: true);
                Assert.That(presenter.LastReloadStagePlayed, Is.EqualTo(allStages[i]));
            }

            Assert.That(presenter.ReloadStageCount, Is.EqualTo(5));
            Assert.That(director.Allocator.GetActiveCount(AudioPriorityTier.CombatFeedback), Is.EqualTo(5));
        }

        [UnityTest]
        public IEnumerator FootstepAudioPresenter_DetectsAsphaltConcreteWoodMetal_WithZeroGcAlloc()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, host, _) = CreateDirectorHost(catalog);
            var footsteps = host.AddComponent<CoopFootstepAudioPresenter>();
            footsteps.Configure(director, catalog);

            CoopSurfaceAudioTag[] surfaces =
            {
                CoopSurfaceAudioTag.Asphalt,
                CoopSurfaceAudioTag.Concrete,
                CoopSurfaceAudioTag.Wood,
                CoopSurfaceAudioTag.Metal
            };

            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(floorGo);
            floorGo.transform.position = new Vector3(0f, -0.5f, 0f);
            floorGo.transform.localScale = new Vector3(10f, 1f, 10f);
            var surfaceTag = floorGo.AddComponent<CoopAudioSurfaceTag>();
            yield return null;

            // Warmup JIT & allocator before measuring GC
            surfaceTag.Surface = CoopSurfaceAudioTag.Asphalt;
            Physics.SyncTransforms();
            footsteps.TickMovement(new Vector3(0f, 0f, 5.4f), isGrounded: true, isSprinting: false, dt: 0.40f);
            footsteps.ResetStride();

            for (int i = 0; i < surfaces.Length; i++)
            {
                surfaceTag.Surface = surfaces[i];
                Physics.SyncTransforms();

                int countBefore = footsteps.FootstepCount;
                long gcBefore = GC.GetAllocatedBytesForCurrentThread();
                footsteps.TickMovement(new Vector3(0f, 0f, 5.4f), isGrounded: true, isSprinting: false, dt: 0.40f);
                long gcAfter = GC.GetAllocatedBytesForCurrentThread();

                Assert.That(footsteps.FootstepCount, Is.EqualTo(countBefore + 1));
                Assert.That(footsteps.LastDetectedSurface, Is.EqualTo(surfaces[i]));
                Assert.That(gcAfter - gcBefore, Is.EqualTo(0L), $"Footstep detection on {surfaces[i]} must allocate 0 bytes.");
            }
        }

        [UnityTest]
        public IEnumerator FourTierHitmarkerAudio_DifferentiatesAllFourTiersByClipAndPitch()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, host, _) = CreateDirectorHost(catalog);
            var presenter = host.AddComponent<CoopWeaponAudioPresenter>();
            presenter.Configure(director, catalog);
            yield return null;

            presenter.OnWeaponHitConfirmed(HitFeedbackTier.ArmorDeflect, HitZoneKind.ArmorVest, Vector3.forward * 5f, Vector3.back, false, 10, OverclockTier.Tier0);
            float armorPitch = presenter.LastHitPitchPlayed;
            AudioClip armorClip = director.GetSlotSource(director.LastPlayedSlotIndex).clip;
            Assert.That(presenter.LastHitTierPlayed, Is.EqualTo(HitFeedbackTier.ArmorDeflect));

            presenter.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, Vector3.forward * 5f, Vector3.back, false, 10, OverclockTier.Tier0);
            float bodyPitch = presenter.LastHitPitchPlayed;
            AudioClip bodyClip = director.GetSlotSource(director.LastPlayedSlotIndex).clip;
            Assert.That(presenter.LastHitTierPlayed, Is.EqualTo(HitFeedbackTier.Body));

            presenter.OnWeaponHitConfirmed(HitFeedbackTier.CriticalHead, HitZoneKind.Head, Vector3.forward * 5f, Vector3.back, false, 100, OverclockTier.Tier0);
            float critPitch = presenter.LastHitPitchPlayed;
            AudioClip critClip = director.GetSlotSource(director.LastPlayedSlotIndex).clip;
            Assert.That(presenter.LastHitTierPlayed, Is.EqualTo(HitFeedbackTier.CriticalHead));

            presenter.OnWeaponHitConfirmed(HitFeedbackTier.KillOrDismember, HitZoneKind.Head, Vector3.forward * 5f, Vector3.back, false, 130, OverclockTier.Tier0);
            float killPitch = presenter.LastHitPitchPlayed;
            AudioClip killClip = director.GetSlotSource(director.LastPlayedSlotIndex).clip;
            Assert.That(presenter.LastHitTierPlayed, Is.EqualTo(HitFeedbackTier.KillOrDismember));

            Assert.That(presenter.HitFeedbackCount, Is.EqualTo(4));
            Assert.That(armorClip, Is.EqualTo(catalog.HitArmorClips[0]));
            Assert.That(bodyClip, Is.EqualTo(catalog.HitBodyClips[0]));
            Assert.That(critClip, Is.EqualTo(catalog.HitCriticalClips[0]));
            Assert.That(killClip, Is.EqualTo(catalog.HitKillClips[0]));

            Assert.That(armorPitch, Is.LessThan(bodyPitch));
            Assert.That(bodyPitch, Is.LessThan(critPitch));
            Assert.That(critPitch, Is.LessThan(killPitch));
        }

        [UnityTest]
        public IEnumerator SixtyConsecutiveAudioPlayAndStepSimulationTicks_AllocateZeroBytes_AndEmitZeroWarnings()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, host, _) = CreateDirectorHost(catalog);
            var presenter = host.AddComponent<CoopWeaponAudioPresenter>();
            presenter.Configure(director, catalog);
            var footsteps = host.AddComponent<CoopFootstepAudioPresenter>();
            footsteps.Configure(director, catalog);

            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(floorGo);
            floorGo.transform.position = new Vector3(0f, -0.5f, 0f);
            floorGo.transform.localScale = new Vector3(20f, 1f, 20f);
            floorGo.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            Physics.SyncTransforms();

            yield return null;

            var carbine = new WeaponId("wpn_ar556_carbine");
            AudioClip threatClip = CreateSilentClip("WarmupThreat", 0.4f);

            // Warmup JIT & pre-warmed voice pools
            for (int w = 0; w < 5; w++)
            {
                director.PlayClip(AudioPriorityTier.ThreatCritical, threatClip, Vector3.forward * 4f, true, 0.9f, 1f, 0.04f, 0.4f, "WarmupThreat");
                presenter.OnWeaponFired(carbine, OverclockTier.Tier1, Vector3.zero, Vector3.forward, Vector3.forward * 10f, null, (uint)(w + 1));
                presenter.OnWeaponHitConfirmed(HitFeedbackTier.CriticalHead, HitZoneKind.Head, Vector3.forward * 6f, Vector3.back, false, 100, OverclockTier.Tier1);
                footsteps.TickMovement(new Vector3(0f, 0f, 5.4f), isGrounded: true, isSprinting: false, dt: 0.4f);
                director.StepSimulation(1f / 60f);
            }

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if ((f % 15) == 0)
                    director.PlayClip(AudioPriorityTier.ThreatCritical, threatClip, Vector3.forward * 6f, true, 0.9f, 1f, 0.04f, 0.35f, "ThreatLoop");

                if ((f % 6) == 0)
                {
                    presenter.OnWeaponFired(carbine, OverclockTier.Tier2, Vector3.zero, Vector3.forward, Vector3.forward * 10f, null, (uint)(f + 10));
                    presenter.OnWeaponHitConfirmed(HitFeedbackTier.Body, HitZoneKind.Torso, Vector3.forward * 6f, Vector3.back, false, 10, OverclockTier.Tier2);
                }

                footsteps.TickMovement(new Vector3(0f, 0f, 5.4f), isGrounded: true, isSprinting: false, dt: 1f / 60f);
                director.StepSimulation(1f / 60f);
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "60 consecutive audio PlayClip + presenter + footstep + StepSimulation ticks must allocate 0 bytes.");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator PlayClipNull_AndPlayClipAtPointNull_DoNotStealVoicesOrTriggerDucking()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, _, _) = CreateDirectorHost(catalog);
            yield return null;

            AudioClip validWeapon = CreateSilentClip("ValidShot", 1.0f);
            for (int i = 0; i < 20; i++)
            {
                Assert.That(director.PlayClip(AudioPriorityTier.WeaponsPlayer, validWeapon, Vector3.zero, true, 0.9f, 1f, 0f, 1.0f, "Valid_" + i), Is.True);
            }

            Assert.That(director.Allocator.GetActiveCount(AudioPriorityTier.WeaponsPlayer), Is.EqualTo(20));
            Assert.That(director.Allocator.GetDroppedCount(AudioPriorityTier.WeaponsPlayer), Is.EqualTo(0));

            Assert.That(director.PlayClip(AudioPriorityTier.WeaponsPlayer, null, Vector3.zero, true, 0.9f, 1f, 0f, 0.35f, "NullWeapon"), Is.False);
            Assert.That(director.PlayClipAtPoint(AudioPriorityTier.ThreatCritical, null, Vector3.forward, 1.0f, 1f, 0f, 0.5f, "NullThreat"), Is.False);

            Assert.That(director.Allocator.GetDroppedCount(AudioPriorityTier.WeaponsPlayer), Is.EqualTo(0),
                "PlayClip(null) must not steal an active voice.");
            Assert.That(director.Allocator.GetActiveCount(AudioPriorityTier.ThreatCritical), Is.EqualTo(0));
            Assert.That(director.Allocator.IsThreatDuckingActive, Is.False,
                "PlayClipAtPoint(null) on Tier 1 must not trigger threat ducking.");
            Assert.That(director.Allocator.TotalStolenCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator PitchDownClip_ScalesDurationByPitch_AndDoesNotTruncatePastClipLength()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, _, _) = CreateDirectorHost(catalog);
            yield return null;

            AudioClip clip = CreateSilentClip("PitchDownClip", 0.50f);
            bool played = director.PlayClip(
                AudioPriorityTier.WeaponsPlayer,
                clip,
                Vector3.zero,
                spatial: false,
                baseVolume: 0.85f,
                basePitch: 0.85f,
                pitchVariation: 0f,
                fallbackDurationSeconds: 0.25f,
                cueKey: "PitchDownTest");

            Assert.That(played, Is.True);
            int slot = director.LastPlayedSlotIndex;
            Assert.That(director.LastPlayedPitch, Is.EqualTo(0.85f).Within(0.001f));

            // Advance just past clip.length (0.50s), still well before scaled duration (0.50 / 0.85 = 0.5882s)
            director.StepSimulation(0.52f);
            Assert.That(director.Allocator.IsSlotActive(slot), Is.True,
                "Voice pitched down to 0.85f must remain active past unscaled clip.length (0.50s).");

            // Advance past scaled duration (0.52 + 0.10 = 0.62s > 0.5882s)
            director.StepSimulation(0.10f);
            Assert.That(director.Allocator.IsSlotActive(slot), Is.False,
                "Voice must release cleanly once scaled duration (clip.length / finalPitch) elapses.");
        }

        [UnityTest]
        public IEnumerator OcclusionRaycast_IgnoresZombieHitboxAndPlayerColliders_WhileOccludingBehindWalls()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, host, listener) = CreateDirectorHost(catalog);
            listener.position = Vector3.zero;

            // Player root collider sharing listener.root
            var playerColliderGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            _spawned.Add(playerColliderGo);
            playerColliderGo.transform.SetParent(listener, false);
            playerColliderGo.transform.localPosition = new Vector3(0f, 0f, 1.0f);

            // Zombie hitbox collider between listener and voice 1
            var zombieGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(zombieGo);
            zombieGo.transform.position = new Vector3(0f, 0f, 4.0f);
            zombieGo.AddComponent<CoopZombieHitbox>().Bind(null, isHead: false);

            // Solid wall collider between listener (0,0,0) and voice 2 (10,0,8) — ray crosses z=4 at x=5
            var wallGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(wallGo);
            wallGo.transform.position = new Vector3(5f, 0f, 4.0f);
            wallGo.transform.localScale = new Vector3(4f, 4f, 0.5f);

            Physics.SyncTransforms();
            yield return null;

            AudioClip cueClip = CreateSilentClip("SpatialVoice", 1.5f);

            Assert.That(director.PlayClipAtPoint(AudioPriorityTier.ThreatCritical, cueClip, new Vector3(0f, 0f, 8.0f), 0.9f, 1f, 0f, 1.5f, "BehindZombie"), Is.True);
            int unoccludedSlot = director.LastPlayedSlotIndex;

            Assert.That(director.PlayClipAtPoint(AudioPriorityTier.ThreatCritical, cueClip, new Vector3(10f, 0f, 8.0f), 0.9f, 1f, 0f, 1.5f, "BehindWall"), Is.True);
            int occludedSlot = director.LastPlayedSlotIndex;

            director.StepSimulation(CoopPriorityAudioDirector.OcclusionIntervalSeconds + 0.02f);

            AudioLowPassFilter unoccludedLpf = director.GetSlotLowPassFilter(unoccludedSlot);
            AudioLowPassFilter occludedLpf = director.GetSlotLowPassFilter(occludedSlot);

            Assert.That(unoccludedLpf.enabled, Is.False,
                "Voice behind CoopZombieHitbox and listener root collider must stay unoccluded with LPF disabled.");
            Assert.That(occludedLpf.enabled, Is.True,
                "Voice behind solid wall must enable AudioLowPassFilter.");
            Assert.That(occludedLpf.cutoffFrequency, Is.LessThan(CoopPriorityAudioDirector.ClearCutoffHz),
                "Occluded voice LPF cutoff must drop below ClearCutoffHz.");

            director.ResetAllVoices();
            Assert.That(director.Allocator.GetActiveCount(AudioPriorityTier.ThreatCritical), Is.EqualTo(0));
            Assert.That(director.Allocator.IsThreatDuckingActive, Is.False);
            Assert.That(occludedLpf.enabled, Is.False);
            Assert.That(director.GetSlotSource(occludedSlot).clip, Is.Null);
        }

        [UnityTest]
        public IEnumerator FootstepPresenter_ActualDisplacement_IgnoresWallPushAndEmitsOnRealMovement()
        {
            CoopAudioCatalogAsset catalog = CreateTestCatalog();
            var (director, host, _) = CreateDirectorHost(catalog);
            host.AddComponent<CoopPlayerController>();
            var footsteps = host.AddComponent<CoopFootstepAudioPresenter>();
            footsteps.Configure(director, catalog);

            var floorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawned.Add(floorGo);
            floorGo.transform.position = new Vector3(0f, -0.5f, 0f);
            floorGo.transform.localScale = new Vector3(30f, 1f, 30f);
            floorGo.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            Physics.SyncTransforms();

            var cc = host.GetComponent<CharacterController>();
            host.transform.position = new Vector3(0f, 1.0f, 0f);
            Physics.SyncTransforms();
            cc.Move(new Vector3(0f, -0.2f, 0f));
            yield return null;
            footsteps.ResetStride();

            // Simulate pushing against a wall (several frames without horizontal displacement)
            for (int i = 0; i < 10; i++)
            {
                cc.Move(new Vector3(0f, -0.05f, 0f));
                yield return null;
            }

            Assert.That(footsteps.FootstepCount, Is.EqualTo(0),
                "Stationary or wall-blocked player must emit zero footsteps.");

            // Move horizontally past WalkStrideMeters (1.55m) over 4 frames (<= 4m per-frame clamp)
            for (int i = 0; i < 4; i++)
            {
                cc.Move(new Vector3(0f, -0.05f, 0.50f));
                yield return null;
            }

            Assert.That(footsteps.FootstepCount, Is.GreaterThanOrEqualTo(1),
                "Actual horizontal displacement past WalkStrideMeters must emit footsteps.");
            Assert.That(footsteps.LastDetectedSurface, Is.EqualTo(CoopSurfaceAudioTag.Wood));
        }
    }
}
