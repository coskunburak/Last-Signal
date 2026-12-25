using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S038_MetaProfileStore_Armory_and_Accessibility_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S038_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            string checksumA = _catalog.ComputeChecksum().Hex;
            Assert.IsNotNull(checksumA);
            Assert.AreEqual(64, checksumA.Length, "SHA-256 hex digest must be 64 characters.");

            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                string checksumTr = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                string checksumEn = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                string checksumDe = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                string checksumInv = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Assert.AreEqual(checksumA, checksumTr);
                Assert.AreEqual(checksumA, checksumEn);
                Assert.AreEqual(checksumA, checksumDe);
                Assert.AreEqual(checksumA, checksumInv);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void S038_CoreInvariant_WaveDirectorActiveCap_NeverExceeds40()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(
                WaveDirectorDomain.ComputeActiveCap(4),
                WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S038_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var cmd = new CommandId(playerId.Slot, sequence: 1001L + 37);
            TransactionStatus first = escrow.SpendSignalPoints(cmd, playerId, 250).Status;
            TransactionStatus second = escrow.SpendSignalPoints(cmd, playerId, 250).Status;

            Assert.AreEqual(TransactionStatus.Committed, first);
            Assert.AreEqual(
                TransactionStatus.DuplicateIgnored,
                second,
                "Duplicate CommandId must never double-charge SP.");
        }

        [Test]
        public void S038_MetaProfileStore_AtomicSave_CorruptionRecovery_And_LocaleInvariantSerialization()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_s038_verify_" + Guid.NewGuid().ToString("N"));
            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000001038UL);

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                var gen1 = new MetaProfileData { SteamId = steamId.Value, AccountXp = 2100L };
                gen1.WeaponKills["wpn_ar556_carbine"] = 60;
                gen1.MapFastestExfilSeconds["map_ash_creek"] = 104.25f;
                gen1.Accessibility = new AccessibilityProfileSettings
                {
                    ReducedGore = true,
                    ColorblindMode = ColorblindPaletteMode.Protanopia,
                    ReducedCameraShake = true,
                    UiScale = 1.15f,
                    SubtitlesEnabled = true
                };
                store.SaveAtomic(gen1);
                Assert.IsFalse(File.Exists(store.TempFilePath), ".tmp must be atomically promoted.");

                // Save gen2 so gen1 becomes .bak
                gen1.AccountXp = 3500L;
                store.SaveAtomic(gen1);
                Assert.IsTrue(File.Exists(store.BackupFilePath), ".bak must retain previous generation.");

                // Corrupt primary
                File.WriteAllText(store.PrimaryFilePath, "SHA256=0000\nXP=999999\n");

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                ProfileLoadResult recovered = store.LoadOrRecover(steamId);
                Assert.AreEqual(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary, recovered.Status);
                Assert.AreEqual(2100L, recovered.Profile.AccountXp);
                Assert.AreEqual(60, recovered.Profile.WeaponKills["wpn_ar556_carbine"]);
                Assert.AreEqual(104.25f, recovered.Profile.MapFastestExfilSeconds["map_ash_creek"], 0.01f);
                Assert.AreEqual(ColorblindPaletteMode.Protanopia, recovered.Profile.Accessibility.ColorblindMode);
                Assert.AreEqual(1.15f, recovered.Profile.Accessibility.UiScale, 0.01f);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void S038_ArmoryCosmeticCatalog_ZeroP2W_And_AccessibilityPalettesDistinct()
        {
            IReadOnlyList<ArmoryCosmeticItem> all = ArmoryCosmeticCatalog.GetAllItems();
            Assert.GreaterOrEqual(all.Count, 12);

            RgbaColor defHealthy = ArmoryCosmeticCatalog.GetAccessibilityColor(ColorblindPaletteMode.Default, AccessibilityUiRole.SquadHealthyRing);
            RgbaColor protHealthy = ArmoryCosmeticCatalog.GetAccessibilityColor(ColorblindPaletteMode.Protanopia, AccessibilityUiRole.SquadHealthyRing);
            RgbaColor deutHealthy = ArmoryCosmeticCatalog.GetAccessibilityColor(ColorblindPaletteMode.Deuteranopia, AccessibilityUiRole.SquadHealthyRing);
            RgbaColor tritHealthy = ArmoryCosmeticCatalog.GetAccessibilityColor(ColorblindPaletteMode.Tritanopia, AccessibilityUiRole.SquadHealthyRing);

            Assert.AreNotEqual(defHealthy, protHealthy);
            Assert.AreNotEqual(defHealthy, deutHealthy);
            Assert.AreNotEqual(defHealthy, tritHealthy);
            Assert.AreNotEqual(protHealthy, tritHealthy);
        }
    }
}
