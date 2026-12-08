using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S019_NGO_Package_Install_and_Bootstrap_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S019_BalanceCatalogChecksum_IsLocaleInvariant()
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
                Assert.AreEqual(checksumA, checksumTr);
                Assert.AreEqual(checksumA, checksumEn);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void S019_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S019_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);
            var cmd = new CommandId(playerId.Slot, sequence: 1001L + 18);
            TransactionStatus first = escrow.SpendSignalPoints(cmd, playerId, 250).Status;
            TransactionStatus second = escrow.SpendSignalPoints(cmd, playerId, 250).Status;
            Assert.AreEqual(TransactionStatus.Committed, first);
            Assert.AreEqual(TransactionStatus.DuplicateIgnored, second,
                "Duplicate CommandId must never double-charge SP.");
        }

        [Test]
        public void S019_PackageManifest_ContainsNgo2xAndMppm_WithoutHdrp()
        {
            string root = FindProjectRoot();
            Assert.That(root, Is.Not.Null, "Could not locate project root containing Packages/manifest.json.");

            string manifest = File.ReadAllText(Path.Combine(root, "Packages", "manifest.json"));
            Assert.That(manifest.Contains("\"com.unity.netcode.gameobjects\": \"2."), Is.True,
                "Packages/manifest.json must declare Unity NGO 2.x.");
            Assert.That(manifest.Contains("\"com.unity.multiplayer.playmode\": \"2."), Is.True,
                "Packages/manifest.json must declare Multiplayer Play Mode (MPPM) 2.x.");
            Assert.That(manifest.Contains("\"com.unity.render-pipelines.universal\": \"17.5.0\""), Is.True,
                "URP 17.5.0 lock must remain intact.");
            Assert.That(manifest.Contains("com.unity.render-pipelines.high-definition"), Is.False,
                "HDRP must never be re-introduced.");
        }

        [Test]
        public void S019_DomainAssembly_HasZeroNetcodeReferences()
        {
            Assembly domainAsm = typeof(CoopConnectionApprovalEvaluator).Assembly;
            AssemblyName[] refs = domainAsm.GetReferencedAssemblies();
            for (int i = 0; i < refs.Length; i++)
            {
                string name = refs[i].Name ?? string.Empty;
                Assert.That(name.StartsWith("Unity.Netcode", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("Unity.Networking", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase), Is.False);
            }
        }

        [Test]
        public void S019_ConnectionApprovalCodec_RoundTripsDeterministicallyAcrossCultures()
        {
            string checksum = _catalog.ComputeChecksum().Hex;
            var payload = new CoopConnectionApprovalPayload(
                CoopConnectionApprovalCodec.CurrentProtocolVersion,
                CoopConnectionApprovalCodec.DefaultBuildTag,
                checksum,
                "Operative_TR");

            byte[] encoded = CoopConnectionApprovalCodec.Encode(payload);
            Assert.That(encoded.Length, Is.LessThanOrEqualTo(CoopConnectionApprovalCodec.MaxPayloadBytes));

            Assert.That(CoopConnectionApprovalCodec.TryDecode(encoded, out CoopConnectionApprovalPayload decoded), Is.True);
            Assert.AreEqual(payload.ProtocolVersion, decoded.ProtocolVersion);
            Assert.AreEqual(payload.BuildTag, decoded.BuildTag);
            Assert.AreEqual(payload.BalanceChecksum, decoded.BalanceChecksum);
            Assert.AreEqual(payload.PlayerName, decoded.PlayerName);

            Assert.That(CoopConnectionApprovalCodec.TryDecode(null, out _), Is.False);
            Assert.That(CoopConnectionApprovalCodec.TryDecode(new byte[] { 1, 2, 3 }, out _), Is.False);
            var corrupt = (byte[])encoded.Clone();
            corrupt[0] = 0x00;
            Assert.That(CoopConnectionApprovalCodec.TryDecode(corrupt, out _), Is.False);
        }

        [Test]
        public void S019_ConnectionApprovalEvaluator_ApprovesUpToFourPlayersAndRejectsFifth()
        {
            string checksum = _catalog.ComputeChecksum().Hex;
            var evaluator = new CoopConnectionApprovalEvaluator(checksum);
            byte[] validPayload = CoopConnectionApprovalCodec.Encode(
                new CoopConnectionApprovalPayload(
                    CoopConnectionApprovalCodec.CurrentProtocolVersion,
                    CoopConnectionApprovalCodec.DefaultBuildTag,
                    checksum,
                    "Player"));

            CoopConnectionApprovalDecision host = evaluator.Evaluate(0UL, validPayload, currentWave: 0, isHostLocalClient: true);
            CoopConnectionApprovalDecision c1 = evaluator.Evaluate(101UL, validPayload, currentWave: 1, isHostLocalClient: false);
            CoopConnectionApprovalDecision c2 = evaluator.Evaluate(102UL, validPayload, currentWave: 2, isHostLocalClient: false);
            CoopConnectionApprovalDecision c3 = evaluator.Evaluate(103UL, validPayload, currentWave: 3, isHostLocalClient: false);
            CoopConnectionApprovalDecision c5 = evaluator.Evaluate(104UL, validPayload, currentWave: 3, isHostLocalClient: false);

            Assert.IsTrue(host.Approved);
            Assert.AreEqual(1, host.AssignedSlot);
            Assert.IsTrue(c1.Approved);
            Assert.AreEqual(2, c1.AssignedSlot);
            Assert.IsTrue(c2.Approved);
            Assert.AreEqual(3, c2.AssignedSlot);
            Assert.IsTrue(c3.Approved);
            Assert.AreEqual(4, c3.AssignedSlot);
            Assert.AreEqual(4, evaluator.ActivePlayerCount);

            Assert.IsFalse(c5.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.MatchFull, c5.Reason);

            Assert.IsTrue(evaluator.ReleaseSlot(102UL));
            Assert.AreEqual(3, evaluator.ActivePlayerCount);

            CoopConnectionApprovalDecision c5Rejoin = evaluator.Evaluate(104UL, validPayload, currentWave: 3, isHostLocalClient: false);
            Assert.IsTrue(c5Rejoin.Approved);
            Assert.AreEqual(3, c5Rejoin.AssignedSlot);
        }

        [Test]
        public void S019_ConnectionApprovalEvaluator_RejectsInvalidProtocolChecksumDuplicateAndLateJoinWave4()
        {
            string checksum = _catalog.ComputeChecksum().Hex;
            var evaluator = new CoopConnectionApprovalEvaluator(checksum);
            byte[] validPayload = CoopConnectionApprovalCodec.Encode(
                new CoopConnectionApprovalPayload(
                    CoopConnectionApprovalCodec.CurrentProtocolVersion,
                    CoopConnectionApprovalCodec.DefaultBuildTag,
                    checksum,
                    "Host"));

            Assert.IsTrue(evaluator.Evaluate(0UL, validPayload, currentWave: 1, isHostLocalClient: true).Approved);

            CoopConnectionApprovalDecision duplicate = evaluator.Evaluate(0UL, validPayload, currentWave: 1, isHostLocalClient: false);
            Assert.IsFalse(duplicate.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.DuplicateClient, duplicate.Reason);

            CoopConnectionApprovalDecision badPayload = evaluator.Evaluate(10UL, new byte[] { 9, 9 }, currentWave: 1, isHostLocalClient: false);
            Assert.IsFalse(badPayload.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.InvalidPayload, badPayload.Reason);

            byte[] badVersionPayload = CoopConnectionApprovalCodec.Encode(
                new CoopConnectionApprovalPayload(99, CoopConnectionApprovalCodec.DefaultBuildTag, checksum, "BadVer"));
            CoopConnectionApprovalDecision badVersion = evaluator.Evaluate(11UL, badVersionPayload, currentWave: 1, isHostLocalClient: false);
            Assert.IsFalse(badVersion.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.ProtocolVersionMismatch, badVersion.Reason);

            byte[] badChecksumPayload = CoopConnectionApprovalCodec.Encode(
                new CoopConnectionApprovalPayload(
                    CoopConnectionApprovalCodec.CurrentProtocolVersion,
                    CoopConnectionApprovalCodec.DefaultBuildTag,
                    new string('0', 64),
                    "BadChecksum"));
            CoopConnectionApprovalDecision badChecksum = evaluator.Evaluate(12UL, badChecksumPayload, currentWave: 1, isHostLocalClient: false);
            Assert.IsFalse(badChecksum.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.BalanceChecksumMismatch, badChecksum.Reason);

            CoopConnectionApprovalDecision lateJoinClosed = evaluator.Evaluate(13UL, validPayload, currentWave: 4, isHostLocalClient: false);
            Assert.IsFalse(lateJoinClosed.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.LateJoinWindowClosed, lateJoinClosed.Reason);

            CoopConnectionApprovalDecision closedSession = evaluator.Evaluate(14UL, validPayload, currentWave: 1, isHostLocalClient: false, isAcceptingConnections: false);
            Assert.IsFalse(closedSession.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.SessionNotAccepting, closedSession.Reason);
        }

        private static string FindProjectRoot()
        {
            string dir = Directory.GetCurrentDirectory();
            for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(dir); depth++)
            {
                if (File.Exists(Path.Combine(dir, "Packages", "manifest.json")))
                    return dir;
                dir = Directory.GetParent(dir)?.FullName;
            }
            return null;
        }
    }
}
