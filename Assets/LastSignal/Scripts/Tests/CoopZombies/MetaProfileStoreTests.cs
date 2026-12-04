using System;
using System.Collections.Generic;
using System.IO;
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
    }
}
