using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S033_Dynamic_Night_and_Blackout_Lighting_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S033_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                string checksumEn = _catalog.ComputeChecksum().Hex;

                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                string checksumTr = _catalog.ComputeChecksum().Hex;

                Assert.IsNotNull(checksumEn);
                Assert.AreEqual(64, checksumEn.Length, "SHA-256 hex digest must be 64 characters.");
                Assert.AreEqual(checksumEn, checksumTr, "Catalog checksum must be invariant across locales.");
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        [Test]
        public void S033_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(
                WaveDirectorDomain.ComputeActiveCap(4),
                WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S033_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId);
            var cmd = new CommandId(playerSlot: 1, sequence: 1001L + 33L);
            TransactionResult first = escrow.SpendSignalPoints(cmd, playerId, costSp: 250);
            TransactionResult second = escrow.SpendSignalPoints(cmd, playerId, costSp: 250);
            Assert.AreEqual(TransactionStatus.Success, first.Status);
            Assert.AreEqual(
                TransactionStatus.DuplicateCommand,
                second.Status,
                "Duplicate CommandId must never double-charge SP.");
        }

        [Test]
        public void S033_ResolveState_MapsAllMatchPhasesAndPowerCombinations()
        {
            Assert.AreEqual(ArenaLightingState.PowerOff, ArenaLightingDomain.ResolveState(MatchPhase.Lobby, false));
            Assert.AreEqual(ArenaLightingState.PowerOff, ArenaLightingDomain.ResolveState(MatchPhase.Intermission, false));
            Assert.AreEqual(ArenaLightingState.PowerOff, ArenaLightingDomain.ResolveState(MatchPhase.Spawning, false));
            Assert.AreEqual(ArenaLightingState.PowerOff, ArenaLightingDomain.ResolveState(MatchPhase.Active, false));
            Assert.AreEqual(ArenaLightingState.PowerOff, ArenaLightingDomain.ResolveState(MatchPhase.EndlessMode, false));
            Assert.AreEqual(ArenaLightingState.PowerOff, ArenaLightingDomain.ResolveState(MatchPhase.SquadWipe, false));

            Assert.AreEqual(ArenaLightingState.PowerOn, ArenaLightingDomain.ResolveState(MatchPhase.Lobby, true));
            Assert.AreEqual(ArenaLightingState.PowerOn, ArenaLightingDomain.ResolveState(MatchPhase.Intermission, true));
            Assert.AreEqual(ArenaLightingState.PowerOn, ArenaLightingDomain.ResolveState(MatchPhase.Spawning, true));
            Assert.AreEqual(ArenaLightingState.PowerOn, ArenaLightingDomain.ResolveState(MatchPhase.Active, true));
            Assert.AreEqual(ArenaLightingState.PowerOn, ArenaLightingDomain.ResolveState(MatchPhase.EndlessMode, true));

            Assert.AreEqual(ArenaLightingState.Blackout, ArenaLightingDomain.ResolveState(MatchPhase.BlackoutWave, false));
            Assert.AreEqual(ArenaLightingState.Blackout, ArenaLightingDomain.ResolveState(MatchPhase.BlackoutWave, true));

            Assert.AreEqual(ArenaLightingState.Exfil, ArenaLightingDomain.ResolveState(MatchPhase.ExfilSiege, false));
            Assert.AreEqual(ArenaLightingState.Exfil, ArenaLightingDomain.ResolveState(MatchPhase.ExfilSiege, true));
            Assert.AreEqual(ArenaLightingState.Exfil, ArenaLightingDomain.ResolveState(MatchPhase.VictoryExfil, false));
            Assert.AreEqual(ArenaLightingState.Exfil, ArenaLightingDomain.ResolveState(MatchPhase.VictoryExfil, true));
        }

        [Test]
        public void S033_BlackoutFlicker_AndExfilStrobe_RespectPhotosensitiveSafetyClamp()
        {
            float minSafeFlicker = float.MaxValue;
            float maxSafeFlicker = float.MinValue;
            float minSafeExfil = float.MaxValue;
            float maxSafeExfil = float.MinValue;
            float maxSafeFlickerStep = 0f;
            float prevSafeFlicker = ArenaLightingDomain.EvaluateBlackoutFlicker(0f, reducedMotionOrPhotosensitive: true);

            for (int i = 0; i <= 400; i++)
            {
                float t = i * 0.025f;
                float rawFlicker = ArenaLightingDomain.EvaluateBlackoutFlicker(t, reducedMotionOrPhotosensitive: false);
                Assert.GreaterOrEqual(rawFlicker, 0.12f);
                Assert.LessOrEqual(rawFlicker, 1.00f);

                float safeFlicker = ArenaLightingDomain.EvaluateBlackoutFlicker(t, reducedMotionOrPhotosensitive: true);
                Assert.GreaterOrEqual(safeFlicker, ArenaLightingDomain.PhotosensitiveBlackoutMinScale);
                Assert.LessOrEqual(safeFlicker, ArenaLightingDomain.PhotosensitiveBlackoutMaxScale);
                if (safeFlicker < minSafeFlicker) minSafeFlicker = safeFlicker;
                if (safeFlicker > maxSafeFlicker) maxSafeFlicker = safeFlicker;

                float step = System.Math.Abs(safeFlicker - prevSafeFlicker);
                if (step > maxSafeFlickerStep) maxSafeFlickerStep = step;
                prevSafeFlicker = safeFlicker;

                float rawExfil = ArenaLightingDomain.EvaluateExfilStrobe(t, reducedMotionOrPhotosensitive: false);
                Assert.GreaterOrEqual(rawExfil, 0.15f);
                Assert.LessOrEqual(rawExfil, 1.00f);

                float safeExfil = ArenaLightingDomain.EvaluateExfilStrobe(t, reducedMotionOrPhotosensitive: true);
                Assert.GreaterOrEqual(safeExfil, ArenaLightingDomain.PhotosensitiveExfilMinPulse);
                Assert.LessOrEqual(safeExfil, ArenaLightingDomain.PhotosensitiveExfilMaxPulse);
                if (safeExfil < minSafeExfil) minSafeExfil = safeExfil;
                if (safeExfil > maxSafeExfil) maxSafeExfil = safeExfil;
            }

            Assert.Greater(maxSafeFlicker - minSafeFlicker, 0.10f);
            Assert.Less(maxSafeFlickerStep, 0.03f, "Photosensitive blackout curve must remain smooth.");
            Assert.Greater(maxSafeExfil - minSafeExfil, 0.10f);

            float nanFlicker = ArenaLightingDomain.EvaluateBlackoutFlicker(float.NaN, reducedMotionOrPhotosensitive: true);
            float infExfil = ArenaLightingDomain.EvaluateExfilStrobe(float.PositiveInfinity, reducedMotionOrPhotosensitive: true);
            Assert.IsFalse(float.IsNaN(nanFlicker));
            Assert.IsFalse(float.IsNaN(infExfil));
        }

        [Test]
        public void S033_StalkerEyeContrastMultiplier_IsStrictlyHigherInBlackoutThanPowerOn()
        {
            float powerOnMult = ArenaLightingDomain.GetStalkerEyeEmissiveMultiplier(ArenaLightingState.PowerOn);
            float powerOffMult = ArenaLightingDomain.GetStalkerEyeEmissiveMultiplier(ArenaLightingState.PowerOff);
            float blackoutMult = ArenaLightingDomain.GetStalkerEyeEmissiveMultiplier(ArenaLightingState.Blackout);

            Assert.Greater(blackoutMult, powerOnMult);
            Assert.Greater(blackoutMult, powerOffMult);

            ArenaLightingProfileSpec powerOnSpec = ArenaLightingDomain.GetProfileSpec(ArenaLightingState.PowerOn);
            ArenaLightingProfileSpec blackoutSpec = ArenaLightingDomain.GetProfileSpec(ArenaLightingState.Blackout);
            Assert.Greater(blackoutSpec.FogDensity, powerOnSpec.FogDensity);
            Assert.Greater(powerOnSpec.FloodlightIntensityScale, blackoutSpec.FloodlightIntensityScale);
        }

        [Test]
        public void S033_FlashlightQualitySpec_PreservesIlluminationInvariantAcrossPresets()
        {
            LightingQualityPreset[] presets =
            {
                LightingQualityPreset.Low,
                LightingQualityPreset.Medium,
                LightingQualityPreset.High
            };

            for (int i = 0; i < presets.Length; i++)
            {
                FlashlightQualitySpec localSpec = ArenaLightingDomain.GetFlashlightQualitySpec(presets[i], isLocalPlayer: true);
                FlashlightQualitySpec remoteSpec = ArenaLightingDomain.GetFlashlightQualitySpec(presets[i], isLocalPlayer: false);

                Assert.IsTrue(localSpec.LightEnabled);
                Assert.IsTrue(remoteSpec.LightEnabled);
                Assert.Greater(localSpec.IntensityMultiplier, 0f);
                Assert.Greater(remoteSpec.IntensityMultiplier, 0f);
                Assert.GreaterOrEqual(localSpec.RangeMeters, 24f);
                Assert.GreaterOrEqual(remoteSpec.RangeMeters, 24f);
            }

            FlashlightQualitySpec lowLocal = ArenaLightingDomain.GetFlashlightQualitySpec(LightingQualityPreset.Low, isLocalPlayer: true);
            Assert.IsFalse(lowLocal.ShadowsEnabled);
            Assert.IsFalse(lowLocal.VolumetricFogEnabled);
            Assert.AreEqual(0, lowLocal.VolumetricQualityTier);

            FlashlightQualitySpec highLocal = ArenaLightingDomain.GetFlashlightQualitySpec(LightingQualityPreset.High, isLocalPlayer: true);
            Assert.IsTrue(highLocal.ShadowsEnabled);
            Assert.IsTrue(highLocal.VolumetricFogEnabled);
            Assert.AreEqual(2, highLocal.VolumetricQualityTier);
        }
    }
}
