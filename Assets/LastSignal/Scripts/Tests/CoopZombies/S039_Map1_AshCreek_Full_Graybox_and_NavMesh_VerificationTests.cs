using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S039_Map1_AshCreek_Full_Graybox_and_NavMesh_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S039_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            string baseChecksum = _catalog.ComputeChecksum().Hex;
            string topoChecksum = _catalog.ComputeAshCreekTopologyChecksum().Hex;

            Assert.IsNotNull(baseChecksum);
            Assert.AreEqual(64, baseChecksum.Length, "BalanceCatalog SHA-256 hex digest must be 64 characters.");
            Assert.IsNotNull(topoChecksum);
            Assert.AreEqual(64, topoChecksum.Length, "Ash Creek topology SHA-256 hex digest must be 64 characters.");

            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                string[] cultures = { "tr-TR", "en-US", "de-DE" };
                for (int i = 0; i < cultures.Length; i++)
                {
                    Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo(cultures[i]);
                    BalanceCatalog c = BalanceCatalog.CreateDefaultV2();
                    Assert.AreEqual(baseChecksum, c.ComputeChecksum().Hex);
                    Assert.AreEqual(topoChecksum, c.ComputeAshCreekTopologyChecksum().Hex);
                }

                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                BalanceCatalog inv = BalanceCatalog.CreateDefaultV2();
                Assert.AreEqual(baseChecksum, inv.ComputeChecksum().Hex);
                Assert.AreEqual(topoChecksum, inv.ComputeAshCreekTopologyChecksum().Hex);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void S039_CoreInvariant_WaveDirectorActiveCap_NeverExceeds40()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(
                WaveDirectorDomain.ComputeActiveCap(4),
                WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S039_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var cmd = new CommandId(playerId.Slot, sequence: 1001L + 38);
            TransactionStatus first = escrow.SpendSignalPoints(cmd, playerId, 250).Status;
            TransactionStatus second = escrow.SpendSignalPoints(cmd, playerId, 250).Status;

            Assert.AreEqual(TransactionStatus.Committed, first);
            Assert.AreEqual(
                TransactionStatus.DuplicateIgnored,
                second,
                "Duplicate CommandId must never double-charge SP.");
            Assert.AreEqual(250, escrow.GetPlayer(playerId).SignalPoints);
        }

        [Test]
        public void S039_AshCreekDoorAndSpawnConfig_EnforcesTopologyInvariants()
        {
            Assert.AreEqual(140.0f, BalanceCatalog.AshCreekArenaExtentMeters);
            Assert.AreEqual(4.5f, BalanceCatalog.AshCreekMinCorridorWidthMeters);
            Assert.AreEqual(14.0f, BalanceCatalog.AshCreekMinKitingRingDiameterMeters);
            Assert.AreEqual(6, _catalog.AshCreekZones.Count);
            Assert.AreEqual(22, _catalog.GetAshCreekTotalWindowCount());
            Assert.AreEqual(6, _catalog.GetAshCreekZoneDoorCount());
            Assert.AreEqual(2, _catalog.GetAshCreekShortcutCount());
            Assert.AreEqual(8, _catalog.AshCreekDoors.Count);

            var adjacency = new Dictionary<int, List<int>>(6);
            for (int i = 0; i < _catalog.AshCreekZones.Count; i++)
                adjacency[_catalog.AshCreekZones[i].ZoneIndex] = new List<int>(4);

            for (int i = 0; i < _catalog.AshCreekDoors.Count; i++)
            {
                ArenaDoorConfigSpec door = _catalog.AshCreekDoors[i];
                Assert.GreaterOrEqual(door.OpeningWidthMeters, BalanceCatalog.AshCreekMinCorridorWidthMeters,
                    $"Door {door.DoorId} opening width must be >= 4.5m.");
                Assert.Greater(door.CostSp, 0);

                if (!adjacency[door.FromZoneIndex].Contains(door.ToZoneIndex))
                    adjacency[door.FromZoneIndex].Add(door.ToZoneIndex);
                if (!adjacency[door.ToZoneIndex].Contains(door.FromZoneIndex))
                    adjacency[door.ToZoneIndex].Add(door.FromZoneIndex);
            }

            // Verify zero dead ends (degree >= 2) and full BFS reachability from Zone 0
            for (int z = 0; z < 6; z++)
                Assert.GreaterOrEqual(adjacency[z].Count, 2, $"Zone {z} must have >= 2 egress paths (0 dead ends).");

            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            visited.Add(0);
            queue.Enqueue(0);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                List<int> nexts = adjacency[cur];
                for (int i = 0; i < nexts.Count; i++)
                {
                    if (visited.Add(nexts[i]))
                        queue.Enqueue(nexts[i]);
                }
            }
            Assert.AreEqual(6, visited.Count, "All 6 Ash Creek zones must be reachable from Zone 0.");

            // Verify all 9 zone/gate IDs map to distinct SpawnNodeFilterDomain bit indices (zero FNV-1a collisions)
            var distinctBits = new HashSet<int>();
            for (int i = 0; i < _catalog.AshCreekZones.Count; i++)
            {
                int bit = SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId(_catalog.AshCreekZones[i].ZoneId));
                Assert.IsTrue(distinctBits.Add(bit),
                    $"ZoneId '{_catalog.AshCreekZones[i].ZoneId}' collided on bit {bit}.");
            }
            for (int i = 0; i < _catalog.AshCreekDoors.Count; i++)
            {
                string targetZone = _catalog.AshCreekDoors[i].TargetZoneId;
                int bit = SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId(targetZone));
                Assert.GreaterOrEqual(bit, 0);
                // Targets matching an existing zone share that zone's bit; extra gates must remain distinct
                bool matchesZone = false;
                for (int z = 0; z < _catalog.AshCreekZones.Count; z++)
                {
                    if (_catalog.AshCreekZones[z].ZoneId == targetZone)
                    {
                        matchesZone = true;
                        break;
                    }
                }
                if (!matchesZone)
                {
                    Assert.IsTrue(distinctBits.Add(bit),
                        $"Door TargetZoneId '{targetZone}' collided on bit {bit}.");
                }
            }
        }

        [Test]
        public void S039_AshCreekDoorsAndShortcuts_EscrowUnlockIdempotency()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 20000);

            long seq = 2001L;
            for (int i = 0; i < _catalog.AshCreekDoors.Count; i++)
            {
                ArenaDoorConfigSpec door = _catalog.AshCreekDoors[i];
                var zoneId = new ZoneId(door.TargetZoneId);
                var cmd = new CommandId(playerId.Slot, seq++);

                TransactionResult first = escrow.UnlockZoneDoor(cmd, playerId, zoneId, door.CostSp);
                Assert.AreEqual(TransactionStatus.Committed, first.Status, $"Door {door.DoorId} unlock should commit.");

                TransactionResult dup = escrow.UnlockZoneDoor(cmd, playerId, zoneId, door.CostSp);
                Assert.AreEqual(TransactionStatus.DuplicateIgnored, dup.Status, $"Duplicate CommandId for {door.DoorId} must be rejected.");

                TransactionResult repeat = escrow.UnlockZoneDoor(new CommandId(playerId.Slot, seq++), playerId, zoneId, door.CostSp);
                Assert.AreEqual(TransactionStatus.ZoneAlreadyUnlocked, repeat.Status, $"Already unlocked {door.DoorId} must not double-charge.");
            }
        }
    }
}
