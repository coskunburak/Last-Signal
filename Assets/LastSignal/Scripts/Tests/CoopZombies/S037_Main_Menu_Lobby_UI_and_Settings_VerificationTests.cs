using System;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S037_Main_Menu_Lobby_UI_and_Settings_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S037_BalanceCatalogChecksum_IsLocaleInvariant()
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
        public void S037_CoreInvariant_WaveDirectorActiveCap_NeverExceeds40()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(
                WaveDirectorDomain.ComputeActiveCap(4),
                WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S037_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var cmd = new CommandId(playerId.Slot, sequence: 1001L + 36);
            TransactionStatus first = escrow.SpendSignalPoints(cmd, playerId, 250).Status;
            TransactionStatus second = escrow.SpendSignalPoints(cmd, playerId, 250).Status;

            Assert.AreEqual(TransactionStatus.Committed, first);
            Assert.AreEqual(
                TransactionStatus.DuplicateIgnored,
                second,
                "Duplicate CommandId must never double-charge SP.");
        }

        [Test]
        public void S037_ConnectionApprovalEvaluator_RejectsBalanceChecksumMismatch()
        {
            string expectedChecksum = _catalog.ComputeChecksum().Hex;
            var evaluator = new CoopConnectionApprovalEvaluator(expectedChecksum, maxPlayers: 4);

            string wrongChecksum = string.Equals(expectedChecksum, new string('0', 64), StringComparison.OrdinalIgnoreCase)
                ? new string('1', 64)
                : new string('0', 64);

            byte[] payload = CoopConnectionApprovalCodec.Encode(new CoopConnectionApprovalPayload(
                CoopConnectionApprovalCodec.CurrentProtocolVersion,
                CoopConnectionApprovalCodec.DefaultBuildTag,
                wrongChecksum,
                "MismatchPeer"));

            CoopConnectionApprovalDecision decision = evaluator.Evaluate(
                clientId: 42UL,
                rawPayload: payload,
                currentWave: 1,
                isHostLocalClient: false,
                isAcceptingConnections: true);

            Assert.IsFalse(decision.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.BalanceChecksumMismatch, decision.Reason);
            Assert.AreEqual("BalanceChecksumMismatch", decision.ReasonText);
            Assert.AreEqual(0, evaluator.ActivePlayerCount);
        }

        [Test]
        public void S037_LobbyMetadataValidator_RejectsChecksumMismatchWithLocalizedKey()
        {
            string localChecksum = _catalog.ComputeChecksum().Hex;
            string remoteChecksum = string.Equals(localChecksum, new string('f', 64), StringComparison.OrdinalIgnoreCase)
                ? new string('e', 64)
                : new string('f', 64);

            var metadata = new CoopLobbyMetadata(
                lobbyId: 9001UL,
                hostSteamId: 76561198000000001UL,
                roomCode: "AB23CD",
                balanceChecksum: remoteChecksum,
                mapId: CoopSessionResilienceConstants.DefaultMapId,
                protocolVersion: CoopConnectionApprovalCodec.CurrentProtocolVersion,
                buildTag: CoopConnectionApprovalCodec.DefaultBuildTag,
                visibility: CoopLobbyVisibility.FriendsOnly,
                maxPlayers: 4);

            CoopLobbyValidationResult result = CoopLobbyMetadataValidator.ValidateJoinCompatibility(
                in metadata,
                localChecksum,
                CoopSessionResilienceConstants.DefaultMapId);

            Assert.IsFalse(result.IsValid);
            Assert.AreEqual(CoopLobbyJoinFailureReason.BalanceChecksumMismatch, result.FailureReason);
            Assert.AreEqual("UI.LOBBY.ERR_CHECKSUM_MISMATCH", result.LocalizationKey);
            Assert.IsNotEmpty(CoopLobbyMetadataValidator.FormatLocalizedFallbackMessage(in result));
        }
    }
}
