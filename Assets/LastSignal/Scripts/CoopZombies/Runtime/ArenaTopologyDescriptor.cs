using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum PolygonSwapAnchorCategory : byte
    {
        FloorSlab = 0,
        PerimeterWall = 1,
        DividerWall = 2,
        CoverProp = 3,
        ZoneDoor = 4,
        ShortcutGate = 5,
        BarricadeWindow = 6,
        ElectricTrap = 7,
        PowerGenerator = 8,
        PerkPedestal = 9,
        OverclockStation = 10,
        SupplyBoxAnchor = 11,
        SupplyBox = 12,
        RelayNode = 13,
        ExfilRadio = 14,
        WallBuy = 15
    }

    [Serializable]
    public struct ArenaZoneDefinition
    {
        public int ZoneId;
        public string ZoneKey;
        public string ZoneNameKey;
        public bool StartsUnlocked;
        public Vector3 BoundsCenter;
        public Vector3 BoundsSize;
        public int[] ConnectedZoneIds;
        public Transform[] ZombieSpawnNodes;
        public CoopBarricadeWindow[] WindowBarricades;
    }

    [Serializable]
    public struct ArenaCorridorDefinition
    {
        public string CorridorId;
        public int FromZoneId;
        public int ToZoneId;
        public Vector3 StartPoint;
        public Vector3 EndPoint;
        public float WidthMeters;
        public bool IsShortcut;
        public int DoorCostSp;
        public CoopZoneDoor DoorComponent;
    }

    [Serializable]
    public struct ArenaKitingRingDefinition
    {
        public string RingId;
        public int ZoneId;
        public Vector3 Center;
        public float DiameterMeters;
        public float InnerIslandRadiusMeters;
    }

    [Serializable]
    public struct ArenaPolygonSwapAnchor
    {
        public string AnchorId;
        public PolygonSwapAnchorCategory Category;
        public Transform TargetTransform;
        public int ZoneIndex;
        public Vector3 GridPositionMeters;
        public Vector3 GridExtentsMeters;
        public bool UsesBottomCenterPivot;
        public string CatalogSlotKey;
    }

    /// <summary>
    /// Authoritative runtime topology and 1u=1m POLYGON swap anchor descriptor for Co-op Zombie arenas (S039 / REQ-MAP-001 / D-001).
    /// </summary>
    public sealed class ArenaTopologyDescriptor : MonoBehaviour
    {
        public string MapId = BalanceCatalog.AshCreekMapId;
        public float ArenaExtentMeters = BalanceCatalog.AshCreekArenaExtentMeters;
        public float MinCorridorWidthMeters = BalanceCatalog.AshCreekMinCorridorWidthMeters;
        public CoopPolygonThemeCatalog ThemeCatalog;
        public ArenaZoneDefinition[] Zones = Array.Empty<ArenaZoneDefinition>();
        public ArenaCorridorDefinition[] Corridors = Array.Empty<ArenaCorridorDefinition>();
        public ArenaKitingRingDefinition[] KitingRings = Array.Empty<ArenaKitingRingDefinition>();
        public Transform[] SupplyBoxAnchors = Array.Empty<Transform>();
        public Transform[] RelayNodeAnchors = Array.Empty<Transform>();
        public ArenaPolygonSwapAnchor[] SwapAnchors = Array.Empty<ArenaPolygonSwapAnchor>();

        /// <summary>
        /// Resolves the swappable prefab strictly through CoopPolygonThemeCatalog (D-001 zero hardcoded paths).
        /// </summary>
        public GameObject ResolveSwapPrefab(PolygonSwapAnchorCategory category)
        {
            if (ThemeCatalog == null)
                return null;

            switch (category)
            {
                case PolygonSwapAnchorCategory.BarricadeWindow:
                    return ThemeCatalog.BarricadePlankPrefab;
                case PolygonSwapAnchorCategory.SupplyBox:
                    return ThemeCatalog.SupplyBoxPrefab;
                case PolygonSwapAnchorCategory.PowerGenerator:
                    return ThemeCatalog.PowerGeneratorPrefab;
                case PolygonSwapAnchorCategory.OverclockStation:
                    return ThemeCatalog.OverclockBenchPrefab;
                case PolygonSwapAnchorCategory.PerkPedestal:
                    return ThemeCatalog.PerkMachinePrefab;
                case PolygonSwapAnchorCategory.WallBuy:
                    return ThemeCatalog.WallBuyFramePrefab;
                case PolygonSwapAnchorCategory.ExfilRadio:
                    return ThemeCatalog.ExfilRadioPrefab;
                case PolygonSwapAnchorCategory.RelayNode:
                    return ThemeCatalog.RelayNodePrefab;
                default:
                    return null;
            }
        }

        public bool TryGetZone(int zoneId, out ArenaZoneDefinition zone)
        {
            if (Zones != null)
            {
                for (int i = 0; i < Zones.Length; i++)
                {
                    if (Zones[i].ZoneId == zoneId)
                    {
                        zone = Zones[i];
                        return true;
                    }
                }
            }

            zone = default;
            return false;
        }

        public int GetZoneDoorCount()
        {
            if (Corridors == null)
                return 0;

            int count = 0;
            for (int i = 0; i < Corridors.Length; i++)
            {
                if (!Corridors[i].IsShortcut && Corridors[i].DoorComponent != null)
                    count++;
            }
            return count;
        }

        public int GetShortcutCount()
        {
            if (Corridors == null)
                return 0;

            int count = 0;
            for (int i = 0; i < Corridors.Length; i++)
            {
                if (Corridors[i].IsShortcut && Corridors[i].DoorComponent != null)
                    count++;
            }
            return count;
        }

        public int GetTotalWindowCount()
        {
            if (Zones == null)
                return 0;

            int count = 0;
            for (int i = 0; i < Zones.Length; i++)
            {
                CoopBarricadeWindow[] windows = Zones[i].WindowBarricades;
                if (windows != null)
                    count += windows.Length;
            }
            return count;
        }

        public void Configure(
            string mapId,
            float arenaExtentMeters,
            float minCorridorWidthMeters,
            CoopPolygonThemeCatalog themeCatalog,
            ArenaZoneDefinition[] zones,
            ArenaCorridorDefinition[] corridors,
            ArenaKitingRingDefinition[] kitingRings,
            Transform[] supplyBoxAnchors,
            Transform[] relayNodeAnchors,
            ArenaPolygonSwapAnchor[] swapAnchors)
        {
            MapId = string.IsNullOrEmpty(mapId) ? BalanceCatalog.AshCreekMapId : mapId;
            ArenaExtentMeters = Mathf.Max(1f, arenaExtentMeters);
            MinCorridorWidthMeters = Mathf.Max(1f, minCorridorWidthMeters);
            ThemeCatalog = themeCatalog;
            Zones = zones ?? Array.Empty<ArenaZoneDefinition>();
            Corridors = corridors ?? Array.Empty<ArenaCorridorDefinition>();
            KitingRings = kitingRings ?? Array.Empty<ArenaKitingRingDefinition>();
            SupplyBoxAnchors = supplyBoxAnchors ?? Array.Empty<Transform>();
            RelayNodeAnchors = relayNodeAnchors ?? Array.Empty<Transform>();
            SwapAnchors = swapAnchors ?? Array.Empty<ArenaPolygonSwapAnchor>();
        }
    }
}
