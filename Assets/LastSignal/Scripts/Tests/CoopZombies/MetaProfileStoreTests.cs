using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class MetaProfileStoreTests
    {
        [Test]
        public void CatalogChecksum_IsDeterministicAndDetectsSingleBalanceTamper()
        {
            var a = BalanceCatalog.CreateDefaultV2();
            var b = BalanceCatalog.CreateDefaultV2();
            Assert.That(a.ComputeChecksum(), Is.EqualTo(b.ComputeChecksum()));

            // Tamper single weapon damage
            b.RegisterWeapon(new WeaponSpec(new WeaponId("wpn_m9_9mm"), "M9 Tact-9mm", 999, 2.2f, 15, 120, 1.7f, 0, false));
            Assert.That(a.ComputeChecksum(), Is.Not.EqualTo(b.ComputeChecksum()));
        }

        [Test]
        public void AtomicSaveAndLoad_QuarantinesCorruptPrimaryAndRecoversBackup()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_meta_test_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000000123UL);

                // Generation 1
                var p = new MetaProfileData { SteamId = steamId.Value, AccountXp = 1200 };
                p.WeaponKills["wpn_m9_9mm"] = 45;
                p.MapHighestWave["ash_creek"] = 18;
                p.MapExfilBadges.Add("ash_creek_exfil");
                store.SaveAtomic(p);

                // Generation 2 (promotes gen 1 to .bak)
                p.AccountXp = 2500;
                store.SaveAtomic(p);

                // Corrupt primary file on disk
                string primaryPath = Path.Combine(tempDir, "meta_profile.dat");
                File.WriteAllText(primaryPath, "SHA256=deadbeef\nXP=9999999\n");

                var recovered = store.LoadOrRecover(steamId);
                Assert.That(recovered.Status, Is.EqualTo(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary));
                Assert.That(recovered.Profile.AccountXp, Is.EqualTo(1200L));
                Assert.That(recovered.Profile.WeaponKills["wpn_m9_9mm"], Is.EqualTo(45));
                Assert.That(recovered.Profile.MapExfilBadges.Contains("ash_creek_exfil"), Is.True);
                Assert.That(File.Exists(recovered.QuarantinedFilePath), Is.True);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void FlushHostDropProgress_PreservesClientEarnedXpAndKills()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_hostdrop_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000000456UL);

                var initial = new MetaProfileData { SteamId = steamId.Value, AccountXp = 900 };
                store.SaveAtomic(initial);

                var deltaKills = new Dictionary<string, int>
                {
                    { "wpn_compact_45", 82 }
                };

                var updated = store.FlushHostDropProgress(steamId, earnedXp: 350, deltaKills);
                Assert.That(updated.AccountXp, Is.EqualTo(1250L));
                Assert.That(updated.AccountLevel, Is.EqualTo(2));
                Assert.That(updated.WeaponKills["wpn_compact_45"], Is.EqualTo(82));

                var reloaded = store.LoadOrRecover(steamId);
                Assert.That(reloaded.Status, Is.EqualTo(ProfileLoadStatus.LoadedPrimary));
                Assert.That(reloaded.Profile.AccountXp, Is.EqualTo(1250L));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void TruncatedPrimaryAndMissingTmp_RecoversFromBackupWithTelemetry()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_trunc_" + Guid.NewGuid().ToString("N"));
            try
            {
                var telemetryCodes = new List<string>();
                var store = new MetaProfileStore(tempDir, telemetryCodes.Add);
                var steamId = new SteamAccountId(76561198000000777UL);

                var p = new MetaProfileData { SteamId = steamId.Value, AccountXp = 3100 };
                p.WeaponKills["wpn_ar556_carbine"] = 120;
                p.WeaponHeadshots["wpn_ar556_carbine"] = 38;
                p.Accessibility = new AccessibilityProfileSettings
                {
                    ReducedGore = true,
                    ColorblindMode = ColorblindPaletteMode.Tritanopia,
                    ReducedCameraShake = true,
                    UiScale = 1.25f,
                    SubtitlesEnabled = false
                };
                store.SaveAtomic(p);
                Assert.That(File.Exists(store.TempFilePath), Is.False, ".tmp must not remain after SaveAtomic.");

                p.AccountXp = 4200;
                store.SaveAtomic(p);
                Assert.That(File.Exists(store.BackupFilePath), Is.True, ".bak must exist after second SaveAtomic.");

                // Truncate primary file mid-payload
                byte[] fullBytes = File.ReadAllBytes(store.PrimaryFilePath);
                byte[] truncated = new byte[Math.Max(8, fullBytes.Length / 3)];
                Array.Copy(fullBytes, truncated, truncated.Length);
                File.WriteAllBytes(store.PrimaryFilePath, truncated);

                ProfileLoadResult res = store.LoadOrRecover(steamId);
                Assert.That(res.Status, Is.EqualTo(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary));
                Assert.That(res.RecoveredFromBackup, Is.True);
                Assert.That(res.TelemetryCode, Is.EqualTo("META_PROFILE_RECOVERED_BAK_FROM_CORRUPT_PRIMARY"));
                Assert.That(telemetryCodes, Contains.Item("META_PROFILE_RECOVERED_BAK_FROM_CORRUPT_PRIMARY"));
                Assert.That(res.Profile.AccountXp, Is.EqualTo(3100L));
                Assert.That(res.Profile.WeaponKills["wpn_ar556_carbine"], Is.EqualTo(120));
                Assert.That(res.Profile.WeaponHeadshots["wpn_ar556_carbine"], Is.EqualTo(38));
                Assert.That(res.Profile.Accessibility.ReducedGore, Is.True);
                Assert.That(res.Profile.Accessibility.ColorblindMode, Is.EqualTo(ColorblindPaletteMode.Tritanopia));
                Assert.That(res.Profile.Accessibility.ReducedCameraShake, Is.True);
                Assert.That(res.Profile.Accessibility.UiScale, Is.EqualTo(1.25f).Within(0.001f));
                Assert.That(res.Profile.Accessibility.SubtitlesEnabled, Is.False);
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void BothPrimaryAndBackupCorrupt_InitializesCleanDefaultWithoutThrowing()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_bothcorrupt_" + Guid.NewGuid().ToString("N"));
            try
            {
                var telemetryCodes = new List<string>();
                var store = new MetaProfileStore(tempDir, telemetryCodes.Add);
                var steamId = new SteamAccountId(76561198000000888UL);

                Directory.CreateDirectory(tempDir);
                File.WriteAllText(store.PrimaryFilePath, "CORRUPT_PRIMARY");
                File.WriteAllText(store.BackupFilePath, "CORRUPT_BACKUP");

                ProfileLoadResult res = store.LoadOrRecover(steamId);
                Assert.That(res.Status, Is.EqualTo(ProfileLoadStatus.CreatedFresh));
                Assert.That(res.TelemetryCode, Is.EqualTo("META_PROFILE_BOTH_CORRUPT_RESET_DEFAULT"));
                Assert.That(telemetryCodes, Contains.Item("META_PROFILE_BOTH_CORRUPT_RESET_DEFAULT"));
                Assert.That(res.Profile.SteamId, Is.EqualTo(steamId.Value));
                Assert.That(res.Profile.AccountXp, Is.EqualTo(0L));
                Assert.That(res.Profile.Accessibility, Is.EqualTo(AccessibilityProfileSettings.CreateDefault()));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void CommitMatchOutcomeIdempotent_RejectsDuplicateSession_AndSeparatesExfilFromWipe()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_idempotent_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000000999UL);

                var kills = new Dictionary<string, int> { { "wpn_m870_pump", 30 } };
                var headshots = new Dictionary<string, int> { { "wpn_m870_pump", 12 } };

                var exfilSummary = new MatchOutcomeSummary(
                    "session_exfil_01",
                    "map_ash_creek",
                    MatchOutcomeType.VictoryExfil,
                    highestWaveReached: 15,
                    baseEarnedXp: 1000L,
                    exfilDurationSeconds: 112.45f,
                    weaponKillsDelta: kills,
                    weaponHeadshotsDelta: headshots);

                MetaProfileData afterExfil = store.CommitMatchOutcomeIdempotent(
                    steamId,
                    in exfilSummary,
                    out MatchOutcomeCommitReceipt firstReceipt,
                    out bool firstDup);

                Assert.That(firstDup, Is.False);
                Assert.That(firstReceipt.IsVictoryExfil, Is.True);
                Assert.That(firstReceipt.BonusXp, Is.GreaterThan(0L));
                Assert.That(afterExfil.AccountXp, Is.EqualTo(firstReceipt.FinalXp));
                Assert.That(afterExfil.MapHighestWave["map_ash_creek"], Is.EqualTo(15));
                Assert.That(afterExfil.MapFastestExfilSeconds["map_ash_creek"], Is.EqualTo(112.45f).Within(0.01f));
                Assert.That(afterExfil.MapExfilBadges.Contains("ash_creek_exfil"), Is.True);

                // Re-commit same sessionId (simulating duplicate callback / reload)
                var storeReloaded = new MetaProfileStore(tempDir);
                MetaProfileData afterDup = storeReloaded.CommitMatchOutcomeIdempotent(
                    steamId,
                    in exfilSummary,
                    out MatchOutcomeCommitReceipt dupReceipt,
                    out bool secondDup);

                Assert.That(secondDup, Is.True);
                Assert.That(dupReceipt.FinalXp, Is.EqualTo(0L));
                Assert.That(afterDup.AccountXp, Is.EqualTo(afterExfil.AccountXp));
                Assert.That(afterDup.WeaponKills["wpn_m870_pump"], Is.EqualTo(30));

                // Wipe on new session should add base XP + wave record, without exfil bonus
                var wipeSummary = new MatchOutcomeSummary(
                    "session_wipe_02",
                    "map_ash_creek",
                    MatchOutcomeType.SquadWipe,
                    highestWaveReached: 19,
                    baseEarnedXp: 400L,
                    exfilDurationSeconds: 0f);

                MetaProfileData afterWipe = storeReloaded.CommitMatchOutcomeIdempotent(
                    steamId,
                    in wipeSummary,
                    out MatchOutcomeCommitReceipt wipeReceipt,
                    out bool wipeDup);

                Assert.That(wipeDup, Is.False);
                Assert.That(wipeReceipt.IsVictoryExfil, Is.False);
                Assert.That(wipeReceipt.BonusXp, Is.EqualTo(0L));
                Assert.That(wipeReceipt.FinalXp, Is.EqualTo(400L));
                Assert.That(afterWipe.AccountXp, Is.EqualTo(afterExfil.AccountXp + 400L));
                Assert.That(afterWipe.MapHighestWave["map_ash_creek"], Is.EqualTo(19));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void WeaponMasteryRules_EvaluatesTiersCorrectly()
        {
            Assert.That(WeaponMasteryRules.Evaluate("wpn_m9_9mm", 10, 2).Tier, Is.EqualTo(WeaponMasteryTier.None));
            Assert.That(WeaponMasteryRules.Evaluate("wpn_m9_9mm", 25, 0).Tier, Is.EqualTo(WeaponMasteryTier.Bronze));
            Assert.That(WeaponMasteryRules.Evaluate("wpn_m9_9mm", 100, 10).Tier, Is.EqualTo(WeaponMasteryTier.Bronze));
            Assert.That(WeaponMasteryRules.Evaluate("wpn_m9_9mm", 100, 25).Tier, Is.EqualTo(WeaponMasteryTier.Silver));
            Assert.That(WeaponMasteryRules.Evaluate("wpn_m9_9mm", 250, 75).Tier, Is.EqualTo(WeaponMasteryTier.Gold));
            Assert.That(WeaponMasteryRules.Evaluate("wpn_m9_9mm", 500, 150).Tier, Is.EqualTo(WeaponMasteryTier.SignalMaster));
        }

        [Test]
        public void LocaleInvariance_SaveUnderTrTrAndLoadUnderEnUs_PreservesFloatsAndChecksum()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_locale_" + Guid.NewGuid().ToString("N"));
            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000000321UL);

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                var p = new MetaProfileData { SteamId = steamId.Value, AccountXp = 2200 };
                p.MapFastestExfilSeconds["map_ash_creek"] = 98.765f;
                p.Accessibility = new AccessibilityProfileSettings
                {
                    ReducedGore = true,
                    ColorblindMode = ColorblindPaletteMode.Deuteranopia,
                    ReducedCameraShake = true,
                    UiScale = 1.35f,
                    SubtitlesEnabled = true
                };
                store.SaveAtomic(p);

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                ProfileLoadResult enLoaded = store.LoadOrRecover(steamId);
                Assert.That(enLoaded.Status, Is.EqualTo(ProfileLoadStatus.LoadedPrimary));
                Assert.That(enLoaded.Profile.MapFastestExfilSeconds["map_ash_creek"], Is.EqualTo(98.765f).Within(0.002f));
                Assert.That(enLoaded.Profile.Accessibility.UiScale, Is.EqualTo(1.35f).Within(0.002f));
                Assert.That(enLoaded.Profile.Accessibility.ColorblindMode, Is.EqualTo(ColorblindPaletteMode.Deuteranopia));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void ArmoryCosmeticCatalog_EnforcesUnlocks_Persists_AndHasZeroGameplayStatModifiers()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_armory_" + Guid.NewGuid().ToString("N"));
            try
            {
                // Reflection check: ArmoryCosmeticItem must expose zero gameplay stat properties
                PropertyInfo[] props = typeof(ArmoryCosmeticItem).GetProperties(BindingFlags.Public | BindingFlags.Instance);
                for (int i = 0; i < props.Length; i++)
                {
                    string name = props[i].Name;
                    Assert.That(name, Does.Not.Contain("Damage").IgnoreCase);
                    Assert.That(name, Does.Not.Contain("FireRate").IgnoreCase);
                    Assert.That(name, Does.Not.Contain("Reload").IgnoreCase);
                    Assert.That(name, Does.Not.Contain("Spread").IgnoreCase);
                    Assert.That(name, Does.Not.Contain("Recoil").IgnoreCase);
                }

                var catalogBefore = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                var profile = new MetaProfileData { SteamId = 76561198000000654UL };
                Assert.That(ArmoryCosmeticCatalog.TryEquip(profile, "camo_emergency_amber"), Is.False, "Locked camo must not equip.");
                Assert.That(ArmoryCosmeticCatalog.TryEquip(profile, "reticle_precision_cross"), Is.False, "Locked reticle must not equip.");

                profile.WeaponKills["wpn_ar556_carbine"] = 110;
                profile.WeaponHeadshots["wpn_ar556_carbine"] = 20;
                profile.MapExfilBadges.Add("ash_creek_exfil");

                Assert.That(ArmoryCosmeticCatalog.TryEquip(profile, "camo_emergency_amber", "wpn_ar556_carbine"), Is.True);
                Assert.That(ArmoryCosmeticCatalog.TryEquip(profile, "reticle_precision_cross"), Is.True);
                Assert.That(ArmoryCosmeticCatalog.TryEquip(profile, "title_ash_creek_extractor"), Is.True);

                var store = new MetaProfileStore(tempDir);
                store.SaveAtomic(profile);
                ProfileLoadResult reloaded = store.LoadOrRecover(new SteamAccountId(profile.SteamId));
                Assert.That(reloaded.Status, Is.EqualTo(ProfileLoadStatus.LoadedPrimary));
                Assert.That(reloaded.Profile.GetEquippedCamoForWeapon("wpn_ar556_carbine"), Is.EqualTo("camo_emergency_amber"));
                Assert.That(reloaded.Profile.EquippedOpticReticleId, Is.EqualTo("reticle_precision_cross"));
                Assert.That(reloaded.Profile.EquippedPlayerTitleId, Is.EqualTo("title_ash_creek_extractor"));

                var catalogAfter = BalanceCatalog.CreateDefaultV2().ComputeChecksum();
                Assert.That(catalogAfter, Is.EqualTo(catalogBefore), "Armory cosmetics must never alter BalanceCatalog.");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
