using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopAccessibilityPlayModeTests
    {
        private static int _sceneSeq;
        private readonly List<GameObject> _spawnedObjects = new List<GameObject>();
        private string _tempProfileDir;

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopGoreSettings.ResetForTests();
            PlayerPrefs.DeleteKey(CoopHitmarkerPresenter.ColorblindModePrefKey);
            PlayerPrefs.DeleteKey(CoopGoreSettings.PrefKey);

            _tempProfileDir = Path.Combine(Path.GetTempPath(), "ls_cz_s038_pm_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempProfileDir);

            Scene isolated = SceneManager.CreateScene($"S038_Accessibility_{++_sceneSeq}");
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

            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDownCleanScene()
        {
            for (int i = _spawnedObjects.Count - 1; i >= 0; i--)
            {
                if (_spawnedObjects[i] != null)
                    UnityEngine.Object.Destroy(_spawnedObjects[i]);
            }
            _spawnedObjects.Clear();

            CoopGoreSettings.ResetForTests();
            PlayerPrefs.DeleteKey(CoopHitmarkerPresenter.ColorblindModePrefKey);
            PlayerPrefs.DeleteKey(CoopGoreSettings.PrefKey);
            Time.timeScale = 1f;

            yield return null;

            if (!string.IsNullOrEmpty(_tempProfileDir) && Directory.Exists(_tempProfileDir))
                Directory.Delete(_tempProfileDir, recursive: true);
        }

        private T CreateComponent<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            _spawnedObjects.Add(go);
            return go.AddComponent<T>();
        }

        [UnityTest]
        public IEnumerator WP01_PrimaryCorruptionRecovery_FallsBackToBackupWithZeroDataLoss()
        {
            var steamId = new SteamAccountId(76561198000010001UL);
            CoopMetaProfileService service = CreateComponent<CoopMetaProfileService>("MetaProfileService");
            service.InitializeForTest(_tempProfileDir, steamId);

            // Commit gen 1 + gen 2 so gen 1 is preserved in .bak
            service.BeginMatchSession("s038_gen1", "map_ash_creek");
            service.RecordPendingProgress(1400L, "wpn_m9_9mm", killsDelta: 32, headshotsDelta: 10, waveReached: 8);
            service.CommitWaveClearCheckpoint(8, waveClearBonusXp: 0L);

            service.BeginMatchSession("s038_gen2", "map_ash_creek");
            service.RecordPendingProgress(900L, "wpn_m9_9mm", killsDelta: 15, headshotsDelta: 5, waveReached: 11);
            service.CommitWaveClearCheckpoint(11, waveClearBonusXp: 0L);

            Assert.IsTrue(File.Exists(service.Store.PrimaryFilePath));
            Assert.IsTrue(File.Exists(service.Store.BackupFilePath));

            // Simulate primary file truncation / corruption on disk
            File.WriteAllText(service.Store.PrimaryFilePath, "SHA256=corrupted\nXP=999999\n");

            LogAssert.Expect(LogType.Warning, new Regex("META_PROFILE_RECOVERED_BAK_FROM_CORRUPT_PRIMARY"));
            LogAssert.Expect(LogType.Warning, new Regex("Primary profile corrupted/missing; recovered from .bak"));

            ProfileLoadResult loadResult = service.ReloadProfile();
            yield return null;

            Assert.AreEqual(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary, loadResult.Status);
            Assert.IsTrue(loadResult.RecoveredFromBackup);
            Assert.AreEqual(1400L, service.CurrentProfile.AccountXp);
            Assert.AreEqual(32, service.CurrentProfile.WeaponKills["wpn_m9_9mm"]);
            Assert.AreEqual(10, service.CurrentProfile.WeaponHeadshots["wpn_m9_9mm"]);
            Assert.AreEqual(8, service.CurrentProfile.MapHighestWave["map_ash_creek"]);
            Assert.IsTrue(File.Exists(loadResult.QuarantinedFilePath));
        }

        [UnityTest]
        public IEnumerator WP02_CommitMatchOutcome_And_FlushOnHostDrop_PersistsAndPreventsDoubleCommit()
        {
            var steamId = new SteamAccountId(76561198000010002UL);
            CoopMetaProfileService service = CreateComponent<CoopMetaProfileService>("MetaProfileService");
            service.InitializeForTest(_tempProfileDir, steamId);

            // 1. Live session -> Wave clear checkpoint -> additional kills -> Host Drop flush
            service.BeginMatchSession("session_hostdrop_01", "map_ash_creek");
            service.RecordPendingProgress(300L, "wpn_compact_45", killsDelta: 20, headshotsDelta: 7, waveReached: 4);
            service.CommitWaveClearCheckpoint(4, waveClearBonusXp: 200L);
            Assert.AreEqual(500L, service.CurrentProfile.AccountXp);

            service.RecordPendingProgress(250L, "wpn_compact_45", killsDelta: 12, headshotsDelta: 4, waveReached: 6);
            service.FlushOnHostDrop();
            service.FlushOnHostDrop(); // Second flush must be idempotent no-op
            yield return null;

            Assert.AreEqual(1, service.HostDropFlushCount);
            Assert.AreEqual(750L, service.CurrentProfile.AccountXp);
            Assert.AreEqual(32, service.CurrentProfile.WeaponKills["wpn_compact_45"]);
            Assert.AreEqual(11, service.CurrentProfile.WeaponHeadshots["wpn_compact_45"]);
            Assert.AreEqual(6, service.CurrentProfile.MapHighestWave["map_ash_creek"]);

            // 2. Exfil match outcome commit + duplicate session guard
            var kills = new Dictionary<string, int> { { "wpn_ar556_carbine", 50 } };
            var headshots = new Dictionary<string, int> { { "wpn_ar556_carbine", 18 } };
            var exfilSummary = new MatchOutcomeSummary(
                "session_exfil_02",
                "map_ash_creek",
                MatchOutcomeType.VictoryExfil,
                highestWaveReached: 15,
                baseEarnedXp: 1000L,
                exfilDurationSeconds: 108.5f,
                weaponKillsDelta: kills,
                weaponHeadshotsDelta: headshots);

            service.CommitMatchOutcome(in exfilSummary);
            Assert.IsFalse(service.LastCommitWasDuplicate);
            long xpAfterExfil = service.CurrentProfile.AccountXp;
            Assert.Greater(xpAfterExfil, 750L + 1000L, "Victory Exfil should award bonus XP.");
            Assert.IsTrue(service.CurrentProfile.MapExfilBadges.Contains("ash_creek_exfil"));
            Assert.AreEqual(108.5f, service.CurrentProfile.MapFastestExfilSeconds["map_ash_creek"], 0.01f);

            // Duplicate commit must be rejected
            service.CommitMatchOutcome(in exfilSummary);
            Assert.IsTrue(service.LastCommitWasDuplicate);
            Assert.AreEqual(xpAfterExfil, service.CurrentProfile.AccountXp);
            Assert.AreEqual(50, service.CurrentProfile.WeaponKills["wpn_ar556_carbine"]);
        }

        [UnityTest]
        public IEnumerator WP03_ArmoryCosmeticOnly_PersistsAcrossReload_And_NeverMutatesWeaponStats()
        {
            BalanceCatalog catalogBefore = BalanceCatalog.CreateDefaultV2();
            string checksumBefore = catalogBefore.ComputeChecksum().Hex;
            WeaponSpec rifleBefore = catalogBefore.Weapons[new WeaponId("wpn_ar556_carbine")];
            WeaponBallisticsSpec ballisticsBefore = catalogBefore.GetBallistics(new WeaponId("wpn_ar556_carbine"));

            var steamId = new SteamAccountId(76561198000010003UL);
            CoopMetaProfileService service = CreateComponent<CoopMetaProfileService>("MetaProfileService");
            service.InitializeForTest(_tempProfileDir, steamId);

            CoopPolygonThemeCatalog themeCatalog = ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>();
            CoopArmoryUiController armory = CreateComponent<CoopArmoryUiController>("ArmoryUi");
            armory.Initialize(service, themeCatalog);
            armory.Open(ArmoryCosmeticCategory.WeaponCamo);
            yield return null;

            // Locked camo must fail to equip and show requirement
            Assert.IsFalse(armory.TryEquipItem("camo_emergency_amber", "wpn_ar556_carbine"));
            Assert.IsTrue(armory.LastStatusMessage.Contains("Locked:", StringComparison.Ordinal));
            Assert.Greater(armory.RenderedRowCount, 0);

            // Award kills/headshots/exfil to unlock cosmetics
            var kills = new Dictionary<string, int> { { "wpn_ar556_carbine", 120 } };
            var headshots = new Dictionary<string, int> { { "wpn_ar556_carbine", 30 } };
            var summary = new MatchOutcomeSummary(
                "session_armory_unlock",
                "map_ash_creek",
                MatchOutcomeType.VictoryExfil,
                highestWaveReached: 15,
                baseEarnedXp: 5000L,
                exfilDurationSeconds: 120f,
                weaponKillsDelta: kills,
                weaponHeadshotsDelta: headshots);
            service.CommitMatchOutcome(in summary);

            armory.SetSelectedWeaponId("wpn_ar556_carbine");
            Assert.IsTrue(armory.TryEquipItem("camo_emergency_amber", "wpn_ar556_carbine"));
            Assert.IsTrue(armory.TryEquipItem("reticle_precision_cross"));
            Assert.IsTrue(armory.TryEquipItem("title_ash_creek_extractor"));

            // Apply camo to weapon viewmodel via MaterialPropertyBlock (zero material instantiation)
            GameObject weaponGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _spawnedObjects.Add(weaponGo);
            CoopWeaponViewModelRig rig = weaponGo.AddComponent<CoopWeaponViewModelRig>();
            Renderer renderer = weaponGo.GetComponent<Renderer>();
            Material sharedBefore = renderer.sharedMaterial;

            Assert.IsTrue(armory.ApplyEquippedCamoToViewModel(rig, "wpn_ar556_carbine"));
            Assert.AreSame(sharedBefore, renderer.sharedMaterial, "Camo must use MaterialPropertyBlock without instantiating materials.");
            Assert.IsTrue(renderer.HasPropertyBlock());

            // Reload from disk and verify persistence + zero stat mutation
            service.ReloadProfile();
            Assert.AreEqual("camo_emergency_amber", service.CurrentProfile.GetEquippedCamoForWeapon("wpn_ar556_carbine"));
            Assert.AreEqual("reticle_precision_cross", service.CurrentProfile.EquippedOpticReticleId);
            Assert.AreEqual("title_ash_creek_extractor", service.CurrentProfile.EquippedPlayerTitleId);
            Assert.AreEqual("ASH CREEK EXTRACTOR", armory.GetEquippedPlayerTitleText());

            BalanceCatalog catalogAfter = BalanceCatalog.CreateDefaultV2();
            Assert.AreEqual(checksumBefore, catalogAfter.ComputeChecksum().Hex);
            WeaponSpec rifleAfter = catalogAfter.Weapons[new WeaponId("wpn_ar556_carbine")];
            WeaponBallisticsSpec ballisticsAfter = catalogAfter.GetBallistics(new WeaponId("wpn_ar556_carbine"));
            Assert.AreEqual(rifleBefore.BodyDamage, rifleAfter.BodyDamage);
            Assert.AreEqual(rifleBefore.ReloadSeconds, rifleAfter.ReloadSeconds, 0.0001f);
            Assert.AreEqual(ballisticsBefore.AdsDurationSeconds, ballisticsAfter.AdsDurationSeconds, 0.0001f);

            UnityEngine.Object.DestroyImmediate(themeCatalog);
        }

        [UnityTest]
        public IEnumerator WP04_DirectionalSubtitlePresenter_FormatsQuadrants_And_ZeroSteadyStateGc()
        {
            var listenerGo = new GameObject("SubtitleListener");
            _spawnedObjects.Add(listenerGo);
            listenerGo.transform.position = Vector3.zero;
            listenerGo.transform.rotation = Quaternion.identity; // +Z forward, +X right

            CoopSubtitlePresenter presenter = CreateComponent<CoopSubtitlePresenter>("SubtitlePresenter");
            presenter.SetListenerTransform(listenerGo.transform);
            presenter.SetSubtitlesEnabled(true);
            yield return null;

            int howlerSlot = presenter.ShowThreatCue(ThreatCueKind.Howler, new Vector3(12f, 0f, 1f), 5.0f);
            int bruteSlot = presenter.ShowThreatCue(ThreatCueKind.Brute, new Vector3(0f, 0f, -10f), 5.0f);
            int stalkerSlot = presenter.ShowThreatCue(ThreatCueKind.Stalker, new Vector3(-9f, 0f, 0f), 5.0f);
            int bomberSlot = presenter.ShowThreatCue(ThreatCueKind.Bomber, new Vector3(0f, 0f, 14f), 5.0f);

            Assert.AreEqual("[HOWLER -> RIGHT]", presenter.GetSlotTextForDiagnostics(howlerSlot));
            Assert.AreEqual("[BRUTE -> BEHIND]", presenter.GetSlotTextForDiagnostics(bruteSlot));
            Assert.AreEqual("[STALKER -> LEFT]", presenter.GetSlotTextForDiagnostics(stalkerSlot));
            Assert.AreEqual("[BOMBER -> AHEAD]", presenter.GetSlotTextForDiagnostics(bomberSlot));

            // Warmup frame before GC measurement
            presenter.TickSubtitles(0.016f);
            yield return null;

            long beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                presenter.TickSubtitles(0.016f);
            }
            long afterAlloc = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0L, afterAlloc - beforeAlloc, "Steady-state directional subtitle ticks must allocate 0 bytes.");

            // Subtitles toggle hides stack without losing cue state
            presenter.SetSubtitlesEnabled(false);
            Assert.IsFalse(presenter.SlotStackRoot.gameObject.activeSelf);
            presenter.SetSubtitlesEnabled(true);
            Assert.IsTrue(presenter.SlotStackRoot.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator WP05_AccessibilityToggles_AllFourApplyCleanly_AndPreserveGameplayFeedback()
        {
            var steamId = new SteamAccountId(76561198000010005UL);
            CoopMetaProfileService service = CreateComponent<CoopMetaProfileService>("MetaProfileService");
            service.InitializeForTest(_tempProfileDir, steamId);

            CoopHitmarkerPresenter hitmarker = CreateComponent<CoopHitmarkerPresenter>("HitmarkerPresenter");
            CoopSubtitlePresenter subtitle = CreateComponent<CoopSubtitlePresenter>("SubtitlePresenter");
            CoopCameraDynamicsPresenter camDynamics = CreateComponent<CoopCameraDynamicsPresenter>("CameraDynamics");
            CoopZombiesHud hud = CreateComponent<CoopZombiesHud>("Hud");
            CoopArmoryUiController armory = CreateComponent<CoopArmoryUiController>("Armory");
            armory.Initialize(service);
            hud.TickHud();
            yield return null;

            var settings = new AccessibilityProfileSettings
            {
                ReducedGore = true,
                ColorblindMode = ColorblindPaletteMode.Deuteranopia,
                ReducedCameraShake = true,
                UiScale = 1.25f,
                SubtitlesEnabled = true
            };
            service.ApplyAccessibilitySettings(in settings, persist: true);
            yield return null;

            // 1. Reduced Gore: enabled, while Hitmarker & Crawler gameplay feedback remain 100% functional
            Assert.IsTrue(CoopGoreSettings.ReducedGoreEnabled);
            hitmarker.NotifyHit(HitFeedbackTier.CriticalHead, isHeadshot: true);
            Assert.AreEqual(HitFeedbackTier.CriticalHead, hitmarker.ActiveTier);
            Assert.Greater(hitmarker.HitmarkerAlpha, 0.5f);

            var dismemberState = new CoopDismembermentState(ZombieArchetype.Shambler, 100f);
            DismemberHitOutcome legOutcome = dismemberState.ApplyHit(HitZoneKind.LeftLeg, 50f, armorMitigated: false, wasHowlerTelegraphing: false);
            Assert.IsTrue(legOutcome.IsCrawler, "Reduced Gore must never suppress Crawler gameplay mechanics.");

            // 2. Colorblind Palette propagation across Hitmarker, Subtitle, Armory, and HUD Squad Rings
            Assert.AreEqual(ColorblindPaletteMode.Deuteranopia, hitmarker.PaletteMode);
            Assert.AreEqual(ColorblindPaletteMode.Deuteranopia, subtitle.ColorblindMode);
            Assert.AreEqual(ColorblindPaletteMode.Deuteranopia, armory.ColorblindMode);

            RgbaColor expectedHealthy = ArmoryCosmeticCatalog.GetAccessibilityColor(
                ColorblindPaletteMode.Deuteranopia,
                AccessibilityUiRole.SquadHealthyRing);
            Transform card1Ring = hud.HudCanvas.transform.Find("SquadCard_1/RingBg/RingFill");
            Assert.IsNotNull(card1Ring);
            Color actualRingCol = card1Ring.GetComponent<Image>().color;
            Assert.AreEqual(expectedHealthy.R, actualRingCol.r, 0.02f);
            Assert.AreEqual(expectedHealthy.G, actualRingCol.g, 0.02f);
            Assert.AreEqual(expectedHealthy.B, actualRingCol.b, 0.02f);

            // 3. Reduced Camera Shake scales CameraMotionScale cleanly
            Assert.AreEqual(CoopMetaProfileService.ReducedCameraShakeScale, camDynamics.CameraMotionScale, 0.001f);

            // 4. UI Scale & SafeArea across 16:9, 16:10, and 21:9
            CanvasScaler hudScaler = hud.HudCanvas.GetComponent<CanvasScaler>();
            Assert.AreEqual(1920f / 1.25f, hudScaler.referenceResolution.x, 0.5f);
            Assert.AreEqual(1080f / 1.25f, hudScaler.referenceResolution.y, 0.5f);

            Vector2[] aspectSizes =
            {
                new Vector2(1920f, 1080f), // 16:9
                new Vector2(1920f, 1200f), // 16:10
                new Vector2(2560f, 1080f)  // 21:9
            };
            for (int i = 0; i < aspectSizes.Length; i++)
            {
                Vector2 screen = aspectSizes[i];
                var safe = new Rect(screen.x * 0.03f, screen.y * 0.03f, screen.x * 0.94f, screen.y * 0.94f);
                subtitle.ApplySafeArea(safe, screen);
                Assert.GreaterOrEqual(subtitle.SafeAreaRoot.anchorMin.x, 0f);
                Assert.GreaterOrEqual(subtitle.SafeAreaRoot.anchorMin.y, 0f);
                Assert.LessOrEqual(subtitle.SafeAreaRoot.anchorMax.x, 1f);
                Assert.LessOrEqual(subtitle.SafeAreaRoot.anchorMax.y, 1f);
            }

            // Reload from disk to confirm persistence of all accessibility toggles
            service.ReloadProfile();
            Assert.IsTrue(service.CurrentProfile.Accessibility.ReducedGore);
            Assert.AreEqual(ColorblindPaletteMode.Deuteranopia, service.CurrentProfile.Accessibility.ColorblindMode);
            Assert.IsTrue(service.CurrentProfile.Accessibility.ReducedCameraShake);
            Assert.AreEqual(1.25f, service.CurrentProfile.Accessibility.UiScale, 0.001f);
        }
    }
}
