using System;
using System.Globalization;
using System.Reflection;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S036_Steamworks_P2P_Transport_and_Lobby_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S036_BalanceCatalogChecksum_IsLocaleInvariant()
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
        public void S036_CoreInvariant_WaveDirectorActiveCap_NeverExceeds40()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(
                WaveDirectorDomain.ComputeActiveCap(4),
                WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S036_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var cmd = new CommandId(playerId.Slot, sequence: 1036L);
            TransactionStatus first = escrow.SpendSignalPoints(cmd, playerId, 250).Status;
            TransactionStatus second = escrow.SpendSignalPoints(cmd, playerId, 250).Status;

            Assert.AreEqual(TransactionStatus.Committed, first);
            Assert.AreEqual(
                TransactionStatus.DuplicateIgnored,
                second,
                "Duplicate CommandId must never double-charge SP.");
        }

        [Test]
        public void S036_TransportMode_IncludesSteamP2P_AndPreservesExistingValues()
        {
            Assert.AreEqual(0, (int)TransportMode.LocalLoopback);
            Assert.AreEqual(1, (int)TransportMode.UnityNgo);
            Assert.AreEqual(2, (int)TransportMode.FishNet);
            Assert.AreEqual(3, (int)TransportMode.SteamP2P);
        }

        [Test]
        public void S036_RoomCodeGenerator_IsDeterministicUnambiguousAndLocaleInvariant()
        {
            const ulong lobbyId = 109775241234567890UL;
            const ulong hostId = 76561198012345678UL;

            string codeA = CoopRoomCodeGenerator.GenerateDeterministic(lobbyId, hostId);
            Assert.IsNotNull(codeA);
            Assert.AreEqual(CoopRoomCodeGenerator.CodeLength, codeA.Length);
            Assert.IsTrue(CoopRoomCodeGenerator.IsValid(codeA));

            for (int i = 0; i < codeA.Length; i++)
            {
                char ch = codeA[i];
                Assert.AreNotEqual('0', ch);
                Assert.AreNotEqual('1', ch);
                Assert.AreNotEqual('I', ch);
                Assert.AreNotEqual('L', ch);
                Assert.AreNotEqual('O', ch);
            }

            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                string codeTr = CoopRoomCodeGenerator.GenerateDeterministic(lobbyId, hostId);

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                string codeEn = CoopRoomCodeGenerator.GenerateDeterministic(lobbyId, hostId);

                Assert.AreEqual(codeA, codeTr);
                Assert.AreEqual(codeA, codeEn);

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                Assert.IsTrue(CoopRoomCodeGenerator.TryNormalize(" ab2-3cd ", out string normalized));
                Assert.AreEqual("AB23CD", normalized);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }

            string codeOtherLobby = CoopRoomCodeGenerator.GenerateDeterministic(lobbyId + 1UL, hostId);
            Assert.AreNotEqual(codeA, codeOtherLobby);

            Assert.IsFalse(CoopRoomCodeGenerator.TryNormalize("01ILO2", out _));
            Assert.IsFalse(CoopRoomCodeGenerator.TryNormalize("ABC", out _));
            Assert.IsFalse(CoopRoomCodeGenerator.TryNormalize(null, out _));
        }

        [Test]
        public void S036_LobbyMetadataValidator_AcceptsMatchingChecksumMapAndProtocol()
        {
            string checksum = _catalog.ComputeChecksum().Hex;
            var remote = new CoopLobbyMetadata(
                lobbyId: 109775241234567890UL,
                hostSteamId: 76561198012345678UL,
                roomCode: "AB23CD",
                balanceChecksum: checksum.ToUpperInvariant(),
                mapId: CoopSessionResilienceConstants.DefaultMapId,
                protocolVersion: CoopConnectionApprovalCodec.CurrentProtocolVersion,
                buildTag: CoopConnectionApprovalCodec.DefaultBuildTag,
                visibility: CoopLobbyVisibility.FriendsOnly,
                maxPlayers: 4);

            CoopLobbyValidationResult result = CoopLobbyMetadataValidator.ValidateJoinCompatibility(
                in remote,
                checksum,
                CoopSessionResilienceConstants.DefaultMapId);

            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(CoopLobbyJoinFailureReason.None, result.FailureReason);
            Assert.AreEqual(string.Empty, CoopLobbyMetadataValidator.FormatLocalizedFallbackMessage(in result));
        }

        [Test]
        public void S036_LobbyMetadataValidator_RejectsBalanceChecksumMismatchWithLocalizedError()
        {
            string localChecksum = _catalog.ComputeChecksum().Hex;
            string wrongChecksum = new string('a', 64);
            if (string.Equals(wrongChecksum, localChecksum, StringComparison.OrdinalIgnoreCase))
                wrongChecksum = new string('b', 64);

            var remote = new CoopLobbyMetadata(
                lobbyId: 109775241234567890UL,
                hostSteamId: 76561198012345678UL,
                roomCode: "AB23CD",
                balanceChecksum: wrongChecksum,
                mapId: CoopSessionResilienceConstants.DefaultMapId,
                protocolVersion: CoopConnectionApprovalCodec.CurrentProtocolVersion,
                buildTag: CoopConnectionApprovalCodec.DefaultBuildTag,
                visibility: CoopLobbyVisibility.Public,
                maxPlayers: 4);

            CoopLobbyValidationResult result = CoopLobbyMetadataValidator.ValidateJoinCompatibility(
                in remote,
                localChecksum,
                CoopSessionResilienceConstants.DefaultMapId);

            Assert.IsFalse(result.IsValid);
            Assert.AreEqual(CoopLobbyJoinFailureReason.BalanceChecksumMismatch, result.FailureReason);
            Assert.AreEqual("UI.LOBBY.ERR_CHECKSUM_MISMATCH", result.LocalizationKey);
            Assert.IsNotEmpty(CoopLobbyMetadataValidator.FormatLocalizedFallbackMessage(in result));
        }

        [Test]
        public void S036_LobbyMetadataValidator_RejectsMapIdAndProtocolMismatch()
        {
            string checksum = _catalog.ComputeChecksum().Hex;

            var wrongMap = new CoopLobbyMetadata(
                lobbyId: 109775241234567890UL,
                hostSteamId: 76561198012345678UL,
                roomCode: "AB23CD",
                balanceChecksum: checksum,
                mapId: "map_industrial_yard",
                protocolVersion: CoopConnectionApprovalCodec.CurrentProtocolVersion,
                buildTag: CoopConnectionApprovalCodec.DefaultBuildTag,
                visibility: CoopLobbyVisibility.Private,
                maxPlayers: 4);

            CoopLobbyValidationResult mapResult = CoopLobbyMetadataValidator.ValidateJoinCompatibility(
                in wrongMap,
                checksum,
                CoopSessionResilienceConstants.DefaultMapId);

            Assert.IsFalse(mapResult.IsValid);
            Assert.AreEqual(CoopLobbyJoinFailureReason.MapIdMismatch, mapResult.FailureReason);
            Assert.AreEqual("UI.LOBBY.ERR_MAP_MISMATCH", mapResult.LocalizationKey);

            var wrongProto = new CoopLobbyMetadata(
                lobbyId: 109775241234567890UL,
                hostSteamId: 76561198012345678UL,
                roomCode: "AB23CD",
                balanceChecksum: checksum,
                mapId: CoopSessionResilienceConstants.DefaultMapId,
                protocolVersion: (ushort)(CoopConnectionApprovalCodec.CurrentProtocolVersion + 1),
                buildTag: CoopConnectionApprovalCodec.DefaultBuildTag,
                visibility: CoopLobbyVisibility.Public,
                maxPlayers: 4);

            CoopLobbyValidationResult protoResult = CoopLobbyMetadataValidator.ValidateJoinCompatibility(
                in wrongProto,
                checksum,
                CoopSessionResilienceConstants.DefaultMapId);

            Assert.IsFalse(protoResult.IsValid);
            Assert.AreEqual(CoopLobbyJoinFailureReason.ProtocolVersionMismatch, protoResult.FailureReason);
            Assert.AreEqual("UI.LOBBY.ERR_PROTOCOL_MISMATCH", protoResult.LocalizationKey);
        }

        [Test]
        public void S036_RichPresenceConnectString_ParsesLobbyIdInvariant()
        {
            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                Assert.IsTrue(CoopRoomCodeGenerator.TryParseRichPresenceLobbyId(
                    "+connect_lobby 109775241234567890",
                    out ulong parsed));
                Assert.AreEqual(109775241234567890UL, parsed);

                Assert.IsTrue(CoopRoomCodeGenerator.TryParseRichPresenceLobbyId(
                    "+CONNECT_LOBBY 987654321012345",
                    out ulong parsedUpper));
                Assert.AreEqual(987654321012345UL, parsedUpper);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }

            Assert.IsFalse(CoopRoomCodeGenerator.TryParseRichPresenceLobbyId("+connect_lobby 0", out _));
            Assert.IsFalse(CoopRoomCodeGenerator.TryParseRichPresenceLobbyId("+connect_lobby abc", out _));
            Assert.IsFalse(CoopRoomCodeGenerator.TryParseRichPresenceLobbyId(string.Empty, out _));
        }

        [Test]
        public void S036_LobbyJoinGuard_PreventsDuplicateJoinsAndSignalsMidSessionLeave()
        {
            var guard = new CoopLobbyJoinGuard();

            Assert.IsTrue(guard.TryBeginCreate(out CoopLobbyJoinFailureReason reason, out bool needsLeave));
            Assert.AreEqual(CoopLobbyJoinFailureReason.None, reason);
            Assert.IsFalse(needsLeave);
            Assert.IsTrue(guard.IsOperationInProgress);

            Assert.IsFalse(guard.TryBeginJoin(222UL, out CoopLobbyJoinFailureReason dupReason, out _));
            Assert.AreEqual(CoopLobbyJoinFailureReason.DuplicateJoinInProgress, dupReason);

            guard.CompleteOperation(111UL);
            Assert.IsFalse(guard.IsOperationInProgress);
            Assert.AreEqual(111UL, guard.CurrentLobbyId);

            Assert.IsFalse(guard.TryBeginJoin(111UL, out CoopLobbyJoinFailureReason sameLobbyReason, out _));
            Assert.AreEqual(CoopLobbyJoinFailureReason.DuplicateJoinInProgress, sameLobbyReason);

            Assert.IsTrue(guard.TryBeginJoin(222UL, out CoopLobbyJoinFailureReason switchReason, out bool switchNeedsLeave));
            Assert.AreEqual(CoopLobbyJoinFailureReason.None, switchReason);
            Assert.IsTrue(switchNeedsLeave);

            guard.FailOperation();
            Assert.IsFalse(guard.IsOperationInProgress);

            guard.MarkLeftLobby();
            Assert.AreEqual(0UL, guard.CurrentLobbyId);
        }

        [Test]
        public void S036_DomainAssembly_HasZeroUnityOrSteamworksReferences()
        {
            Assembly domainAsm = typeof(ICoopNetworkTransport).Assembly;
            AssemblyName[] refs = domainAsm.GetReferencedAssemblies();
            for (int i = 0; i < refs.Length; i++)
            {
                string name = refs[i].Name ?? string.Empty;
                Assert.That(name.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("UnityEditor", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("Unity.Netcode", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("Facepunch", StringComparison.OrdinalIgnoreCase), Is.False);
            }
        }
    }
}
